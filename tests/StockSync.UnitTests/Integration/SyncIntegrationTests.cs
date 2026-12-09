using System.Net;
using System.Text;
using StockSync.Domain.Entities;
using StockSync.Domain.Enums;
using StockSync.Infrastructure.Hosting;

namespace StockSync.UnitTests.Integration;

/// <summary>
/// Проверяет совместную работу всех сервиса синхронизации товарных остатков
/// </summary>
[Trait("Category", "Integration")]
public sealed class SyncIntegrationTests
{
    /// <summary>
    /// Проверяет полный проход с загрузкой маппинга, разбиением на батчи и проверкой остатков
    /// </summary>
    [Fact]
    public async Task Normal_UpdatesAndVerifiesAllBatches()
    {
        using var fixture = new SyncIntegrationFixture();

        await fixture.WriteCsvAsync(
            """
            1010;0
            1020;7
            1030;9
            """);

        var (ExitCode, Status) = await fixture.RunAsync();

        var run = Assert.IsType<SyncRun>(Status.Run);

        Assert.Equal(SyncExitCode.Success, ExitCode);
        Assert.Equal(SyncMode.Normal, run.Mode);
        Assert.True(run.Success);
        Assert.NotNull(run.FinishedAt);

        Assert.Equal(1, run.Attempts);
        Assert.Equal(3, run.UpdatedCount);
        Assert.Equal(0, run.FailedCount);

        Assert.Empty(Status.Failures);

        Assert.Equal(1, fixture.Api.CatalogCalls);
        Assert.Equal(2, fixture.Api.Writes.Count);
        Assert.Equal(2, fixture.Api.ReadCalls);

        Assert.Equal(3, fixture.Api.Stocks.Count);

        Assert.Equal(0, fixture.Api.Stocks[101]);
        Assert.Equal(7, fixture.Api.Stocks[102]);
        Assert.Equal(9, fixture.Api.Stocks[103]);

        Assert.All(fixture.Api.Writes, batch => Assert.InRange(batch.Count, 1, 2));
    }

    /// <summary>
    /// Проверяет исключение всех повторяющихся штрихкодов и сохранение ошибок в базе данных
    /// </summary>
    [Fact]
    public async Task Normal_DuplicatesAreExcludedAndReported()
    {
        using var fixture = new SyncIntegrationFixture();

        await fixture.WriteCsvAsync(
            """
            1010;5
            1010;5
            1020;9
            """);

        var (ExitCode, Status) = await fixture.RunAsync();

        var run = Assert.IsType<SyncRun>(Status.Run);

        Assert.Equal(SyncExitCode.Failed, ExitCode);
        Assert.False(run.Success);
        Assert.Equal(1, run.Attempts);
        Assert.Equal(1, run.UpdatedCount);
        Assert.Equal(2, run.FailedCount);

        Assert.Equal(2, Status.Failures.Count);

        Assert.All(Status.Failures, failure =>
        {
            Assert.Equal(FailureReason.DuplicateBarcode, failure.Reason);
            Assert.Equal("1010", failure.Barcode);
        });

        Assert.False(fixture.Api.Stocks.ContainsKey(101));
        Assert.Equal(9, fixture.Api.Stocks[102]);

        var batch = Assert.Single(fixture.Api.Writes);

        Assert.Equal(102UL, Assert.Single(batch).Key);
    }

    /// <summary>
    /// Проверяет переход в Fallback при отсутствии или устаревании файла товарных остатков
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Fallback_UpdatesAllUniqueMappings(bool missingFile)
    {
        using var fixture = new SyncIntegrationFixture();

        await fixture.WriteCsvAsync("1010;15");

        var (ExitCode, Status) = await fixture.RunAsync();

        Assert.Equal(SyncExitCode.Success, ExitCode);

        Assert.Equal(15, fixture.Api.Stocks[101]);

        if (missingFile)
            File.Delete(fixture.FilePath);
        else
            File.SetLastWriteTimeUtc(fixture.FilePath, DateTime.UtcNow.AddMinutes(-61));

        var result = await fixture.RunAsync();

        var run = Assert.IsType<SyncRun>(result.Status.Run);

        Assert.Equal(SyncExitCode.Success, result.ExitCode);
        Assert.Equal(SyncMode.Fallback, run.Mode);
        Assert.True(run.Success);
        Assert.Equal(3, run.UpdatedCount);
        Assert.Equal(0, run.FailedCount);

        Assert.Empty(result.Status.Failures);

        Assert.Equal(3, fixture.Api.Stocks.Count);

        Assert.All(fixture.Api.Stocks.Values, amount => Assert.Equal(1, amount));

        Assert.Equal(1, fixture.Api.CatalogCalls);
    }

    /// <summary>
    /// Проверяет повтор после HTTP 429 и повторное чтение изменившегося CSV-файла
    /// </summary>
    [Fact]
    public async Task Retry_AfterRateLimit_RereadsEntireFile()
    {
        using var fixture = new SyncIntegrationFixture();

        await fixture.WriteCsvAsync(
            """
            1010;10
            1020;20
            """);

        fixture.Api.BeforeWrite = call =>
        {
            if (call != 1)
                return null;

            File.WriteAllText(fixture.FilePath, "баркод;остаток\n1010;30\n1020;40");

            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent(
                    """
                    {
                      "title": "too many requests",
                      "status": 429
                    }
                    """,
                    Encoding.UTF8,
                    "application/problem+json")
            };

            response.Headers.TryAddWithoutValidation("X-Ratelimit-Retry", "1");

            return response;
        };

        var (ExitCode, Status) = await fixture.RunAsync();

        var run = Assert.IsType<SyncRun>(Status.Run);

        Assert.Equal(SyncExitCode.Success, ExitCode);
        Assert.True(run.Success);
        Assert.Equal(2, run.Attempts);
        Assert.Equal(2, run.UpdatedCount);

        Assert.Empty(Status.Failures);

        Assert.Equal(1, fixture.Api.CatalogCalls);

        var writes = fixture.Api.Writes.ToArray();

        Assert.Equal(2, writes.Length);

        Assert.Equal(10, writes[0][101]);
        Assert.Equal(20, writes[0][102]);

        Assert.Equal(30, writes[1][101]);
        Assert.Equal(40, writes[1][102]);

        Assert.Equal(30, fixture.Api.Stocks[101]);
        Assert.Equal(40, fixture.Api.Stocks[102]);
    }

    /// <summary>
    /// Проверяет исключение товара с постоянной ошибкой HTTP 409 из последующих попыток
    /// </summary>
    [Fact]
    public async Task Retry_PermanentProductError_ExcludesFailedProduct()
    {
        using var fixture = new SyncIntegrationFixture();

        await fixture.WriteCsvAsync(
            """
            1010;10
            1020;20
            """);

        fixture.Api.BeforeWrite = call =>
        {
            if (call != 1)
                return null;

            return new HttpResponseMessage(HttpStatusCode.Conflict)
            {
                Content = new StringContent(
                    """
                    [
                      {
                        "code": "NotFound",
                        "message": "Product not found",
                        "requestId": "request-conflict",
                        "data": [
                          {
                            "chrtId": 101,
                            "amount": 10
                          }
                        ]
                      }
                    ]
                    """,
                    Encoding.UTF8, "application/json")
            };
        };

        var (ExitCode, Status) = await fixture.RunAsync();

        var run = Assert.IsType<SyncRun>(Status.Run);

        Assert.Equal(SyncExitCode.Failed, ExitCode);
        Assert.False(run.Success);

        Assert.Equal(2, run.Attempts);
        Assert.Equal(1, run.UpdatedCount);
        Assert.Equal(1, run.FailedCount);

        var failure = Assert.Single(Status.Failures);

        Assert.Equal(FailureReason.PermanentProductError, failure.Reason);

        Assert.Equal(101UL, failure.ChrtId);
        Assert.Equal(409, failure.HttpStatus);
        Assert.Equal("request-conflict", failure.RequestId);

        var writes = fixture.Api.Writes.ToArray();

        Assert.Equal(2, writes.Length);
        Assert.Equal(2, writes[0].Count);

        Assert.Equal(102UL, Assert.Single(writes[1]).Key);

        Assert.False(fixture.Api.Stocks.ContainsKey(101));
        Assert.Equal(20, fixture.Api.Stocks[102]);
    }

    /// <summary>
    /// Проверяет обнаружение расхождения между отправленным и полученным остатком
    /// </summary>
    [Fact]
    public async Task Verification_Mismatch_ReturnsFailedResult()
    {
        using var fixture = new SyncIntegrationFixture();

        await fixture.WriteCsvAsync("1010;10");

        fixture.Api.MismatchReadback = true;

        var (ExitCode, Status) = await fixture.RunAsync(maxAttempts: 1);

        var run = Assert.IsType<SyncRun>(Status.Run);

        Assert.Equal(SyncExitCode.Failed, ExitCode);
        Assert.False(run.Success);

        Assert.Equal(1, run.Attempts);
        Assert.Equal(0, run.UpdatedCount);
        Assert.Equal(1, run.FailedCount);

        Assert.Equal(10, fixture.Api.Stocks[101]);
        Assert.Equal(1, fixture.Api.ReadCalls);

        var failure = Assert.Single(Status.Failures);

        Assert.Equal(FailureReason.StockVerificationFailed, failure.Reason);

        Assert.Equal(101UL, failure.ChrtId);
    }

    /// <summary>
    /// Проверяет обнуление ранее положительного остатка при отсутствии товара в актуальной складской выгрузке
    /// </summary>
    [Fact]
    public async Task Normal_ProductSoldOut_UpdatesStockToZero()
    {
        using var fixture = new SyncIntegrationFixture();

        await fixture.WriteCsvAsync("1010;15");

        var (ExitCode, Status) = await fixture.RunAsync();

        Assert.Equal(SyncExitCode.Success, ExitCode);
        Assert.Equal(15, fixture.Api.Stocks[101]);

        await fixture.WriteCsvAsync("1010;0");

        var result = await fixture.RunAsync();

        var run = Assert.IsType<SyncRun>(result.Status.Run);

        Assert.Equal(SyncExitCode.Success, result.ExitCode);
        Assert.Equal(SyncMode.Normal, run.Mode);
        Assert.True(run.Success);
        Assert.Equal(1, run.Attempts);
        Assert.Equal(1, run.UpdatedCount);
        Assert.Equal(0, run.FailedCount);

        Assert.Empty(result.Status.Failures);
        Assert.Equal(0, fixture.Api.Stocks[101]);

        var writes = fixture.Api.Writes.ToArray();

        Assert.Equal(2, writes.Length);
        Assert.Equal(15, writes[0][101]);
        Assert.Equal(0, writes[1][101]);
    }

    /// <summary>
    /// Проверяет суммирование остатков разных штрихкодов одного размера с последующей проверкой через API
    /// </summary>
    [Fact]
    public async Task Normal_MultipleBarcodesForSameSize_AggregatesStocks()
    {
        using var fixture = new SyncIntegrationFixture();

        await fixture.WriteCsvAsync(
            """
            1010;15
            1011;25
            1020;0
            1030;10
            """);

        var (ExitCode, Status) = await fixture.RunAsync();

        var run = Assert.IsType<SyncRun>(Status.Run);

        Assert.Equal(SyncExitCode.Success, ExitCode);
        Assert.Equal(SyncMode.Normal, run.Mode);
        Assert.True(run.Success);

        Assert.Equal(1, run.Attempts);
        Assert.Equal(3, run.UpdatedCount);
        Assert.Equal(0, run.FailedCount);

        Assert.Empty(Status.Failures);

        Assert.Equal(3, fixture.Api.Stocks.Count);

        Assert.Equal(40, fixture.Api.Stocks[101]);
        Assert.Equal(0, fixture.Api.Stocks[102]);
        Assert.Equal(10, fixture.Api.Stocks[103]);

        var sentStocks = fixture.Api.Writes.SelectMany(batch => batch).ToArray();

        Assert.Equal(3, sentStocks.Length);

        Assert.Single(sentStocks, stock => stock.Key == 101 && stock.Value == 40);
    }
}