using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StockSync.Application.Common.Interfaces;
using StockSync.Infrastructure.Extensions;
using StockSync.Application.Common.Models.Wildberries;
using StockSync.Infrastructure.Options;
using StockSync.Infrastructure.Wildberries.Clients;

namespace StockSync.UnitTests.Wildberries;

/// <summary>
/// Проверяет контракты клиентов Wildberries без реальных запросов к API
/// </summary>
public sealed class WbClientTests
{
    /// <summary>
    /// Проверяет точный PUT-контракт и обработку ответа без тела
    /// </summary>
    [Fact]
    public async Task UpdateStocksAsync_ValidBatch_SendsExactJson()
    {
        using var http = CreateClient(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("https://marketplace.example/api/v3/stocks/42", request.RequestUri!.AbsoluteUri);
            Assert.Equal("marketplace-test-token", Assert.Single(request.Headers.GetValues("Authorization")));

            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var item = json.RootElement.GetProperty("stocks")[0];

            Assert.Equal(2, item.EnumerateObject().Count());
            Assert.Equal(ulong.MaxValue, item.GetProperty("chrtId").GetUInt64());
            Assert.Equal(138, item.GetProperty("amount").GetInt32());
            Assert.False(item.TryGetProperty("chrtID", out _));
            Assert.False(item.TryGetProperty("sku", out _));

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        var client = new WbStocksClient(http, CreateOptions(), TimeProvider.System);

        var result = await client.UpdateStocksAsync(42, [new StockBalance { ChrtId = ulong.MaxValue, Amount = 138 }], CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(204, result.HttpStatusCode);
    }

    /// <summary>
    /// Проверяет отказ от передачи батчей недопустимого размера или остатка
    /// </summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1001, 1)]
    [InlineData(1, -1)]
    [InlineData(1, 100001)]
    public async Task UpdateStocksAsync_InvalidBatch_DoesNotSendRequest(int count, int amount)
    {
        using var http = CreateClient((_, _) => throw new InvalidOperationException("Не должен отправляться запрос."));

        var client = new WbStocksClient(http, CreateOptions(), TimeProvider.System);
        var stocks = Enumerable.Range(1, count).Select(id => new StockBalance { ChrtId = (ulong)id, Amount = amount }).ToArray();

        var result = await client.UpdateStocksAsync(42, stocks, CancellationToken.None);
        Assert.Equal(WbFailureKind.Configuration, result.FailureKind);
    }

    /// <summary>
    /// Проверяет допустимость максимального батча и нулевого остатка на уровне API
    /// </summary>
    [Fact]
    public async Task UpdateStocksAsync_MaximumBatch_AcceptsZeroStock()
    {
        using var http = CreateClient(async (request, ct) =>
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var stocks = json.RootElement.GetProperty("stocks");
            Assert.Equal(1000, stocks.GetArrayLength());
            Assert.Equal(0, stocks[0].GetProperty("amount").GetInt32());
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        var client = new WbStocksClient(http, CreateOptions(), TimeProvider.System);
        var stocks = Enumerable.Range(1, 1000).Select(id => new StockBalance { ChrtId = (ulong)id, Amount = 0 }).ToArray();

        Assert.True((await client.UpdateStocksAsync(42, stocks, CancellationToken.None)).IsSuccess);
    }

    /// <summary>
    /// Проверяет точный контракт чтения остатков и возвращаемые данные
    /// </summary>
    [Fact]
    public async Task GetStocksAsync_ValidResponse_ReturnsBalances()
    {
        using var http = CreateClient(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.EndsWith("/api/v3/stocks/42", request.RequestUri!.AbsoluteUri);
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal(123UL, json.RootElement.GetProperty("chrtIds")[0].GetUInt64());

            return JsonResponse(HttpStatusCode.OK, """{"stocks":[{"chrtId":123,"amount":138}]}""");
        });

        var client = new WbStocksClient(http, CreateOptions(), TimeProvider.System);
        var result = await client.GetStocksAsync(42, [123UL], CancellationToken.None);

        Assert.True(result.IsSuccess);
        var stock = Assert.Single(result.Data!);
        Assert.Equal(123UL, stock.ChrtId);
        Assert.Equal(138, stock.Amount);
    }

    /// <summary>
    /// Проверяет отсутствие успешного результата при нарушении JSON-контракта
    /// </summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("not json")]
    [InlineData("{\"stocks\":[{\"chrtID\":123,\"amount\":138}]}")]
    public async Task GetStocksAsync_InvalidResponse_ReturnsError(string body)
    {
        using var http = CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, body)));

        var client = new WbStocksClient(http, CreateOptions(), TimeProvider.System);
        var result = await client.GetStocksAsync(42, [123UL], CancellationToken.None);

        Assert.Equal(WbFailureKind.InvalidResponse, result.FailureKind);
        Assert.Null(result.Data);
    }

    /// <summary>
    /// Проверяет получение склада и его признаков обработки и удаления
    /// </summary>
    [Fact]
    public async Task GetWarehousesAsync_ValidResponse_ReturnsWarehouses()
    {
        using var http = CreateClient((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/v3/warehouses", request.RequestUri!.AbsolutePath);
            Assert.Equal("marketplace-test-token", Assert.Single(request.Headers.GetValues("Authorization")));
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """
                [{"id":42,"name":"Склад","cargoType":1,"deliveryType":1,"isProcessing":true,"isDeleting":false}]
                """));
        });

        var client = new WbWarehousesClient(http, CreateOptions(), TimeProvider.System);
        var result = await client.GetWarehousesAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        var warehouse = Assert.Single(result.Data!);
        Assert.Equal(42L, warehouse.Id);
        Assert.Equal(1, warehouse.DeliveryType);
        Assert.True(warehouse.IsProcessing);
        Assert.False(warehouse.IsDeleting);
    }

    /// <summary>
    /// Проверяет пагинацию карточек, точный курсор и использование отдельного токена
    /// </summary>
    [Fact]
    public async Task GetProductMappingsAsync_MultiplePages_UsesCursorAndReturnsAllMappings()
    {
        var calls = 0;

        using var http = CreateClient(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/content/v2/get/cards/list", request.RequestUri!.AbsolutePath);
            Assert.Equal("content-test-token", Assert.Single(request.Headers.GetValues("Authorization")));

            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var settings = json.RootElement.GetProperty("settings");
            Assert.True(settings.GetProperty("sort").GetProperty("ascending").GetBoolean());
            Assert.Equal(-1, settings.GetProperty("filter").GetProperty("withPhoto").GetInt32());

            var cursor = settings.GetProperty("cursor");
            Assert.Equal(100, cursor.GetProperty("limit").GetInt32());

            if (calls++ == 0)
            {
                Assert.False(cursor.TryGetProperty("nmID", out _));
                Assert.False(cursor.TryGetProperty("updatedAt", out _));
                return JsonResponse(HttpStatusCode.OK, CreatePage(100, 1, 100));
            }

            Assert.Equal(100L, cursor.GetProperty("nmID").GetInt64());
            Assert.Equal("2026-01-01T00:00:00Z", cursor.GetProperty("updatedAt").GetString());

            return JsonResponse(HttpStatusCode.OK, CreatePage(1, 101, 101));
        }, "https://content.example");

        var client = new WbContentClient(http, CreateOptions(), TimeProvider.System);
        var result = await client.GetProductMappingsAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, calls);
        Assert.Equal(101, result.Data!.Count);
        Assert.Equal("00101", Assert.Single(result.Data[^1].Barcodes));
        Assert.Equal(101UL, result.Data[^1].ChrtId);
    }

    /// <summary>
    /// Проверяет остановку пагинации при повторном курсоре
    /// </summary>
    [Fact]
    public async Task GetProductMappingsAsync_RepeatedCursor_ReturnsInvalidResponse()
    {
        var calls = 0;
        using var http = CreateClient((_, _) =>
        {
            calls++;
            Assert.True(calls <= 2);
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, CreatePage(100, 1, 100)));
        });

        var client = new WbContentClient(http, CreateOptions(), TimeProvider.System);
        var result = await client.GetProductMappingsAsync(CancellationToken.None);

        Assert.Equal(WbFailureKind.InvalidResponse, result.FailureKind);
        Assert.Null(result.Data);
        Assert.Equal(2, calls);
    }

    /// <summary>
    /// Проверяет исключение частичных данных при ошибке последующей страницы
    /// </summary>
    [Fact]
    public async Task GetProductMappingsAsync_SecondPageFails_DoesNotReturnPartialMapping()
    {
        var calls = 0;
        using var http = CreateClient((_, _) => Task.FromResult(calls++ == 0 ? JsonResponse(HttpStatusCode.OK, CreatePage(100, 1, 100))
            : JsonResponse(HttpStatusCode.InternalServerError, "{}")));

        var client = new WbContentClient(http, CreateOptions(), TimeProvider.System);
        var result = await client.GetProductMappingsAsync(CancellationToken.None);

        Assert.Equal(WbFailureKind.Http, result.FailureKind);
        Assert.Equal(500, result.HttpStatusCode);
        Assert.Null(result.Data);
    }

    /// <summary>
    /// Проверяет использование токена маркетплейса при отсутствии отдельного токена контента
    /// </summary>
    [Fact]
    public async Task GetProductMappingsAsync_NoContentToken_UsesMarketplaceToken()
    {
        var options = CreateOptions();
        options.Value.ContentToken = string.Empty;

        using var http = CreateClient((request, _) =>
        {
            Assert.Equal("marketplace-test-token", Assert.Single(request.Headers.GetValues("Authorization")));
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, CreatePage(0, 1, 1)));
        });

        var client = new WbContentClient(http, options, TimeProvider.System);
        var result = await client.GetProductMappingsAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Data!);
    }

    /// <summary>
    /// Проверяет разбор массива ошибок 409 и проблемных товарных позиций
    /// </summary>
    [Fact]
    public async Task UpdateStocksAsync_Conflict_ReturnsErrorItems()
    {
        using var http = CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.Conflict, """
            [{"code":"NotFound","message":"Not found","data":[{"chrtId":123,"amount":11,"sku":""}]},
             {"code":"StoreIsProcessing","message":"The store is processing"}]
            """)));

        var client = new WbStocksClient(http, CreateOptions(), TimeProvider.System);
        var result = await client.UpdateStocksAsync(42, [new StockBalance { ChrtId = 123, Amount = 11 }], CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(409, result.HttpStatusCode);
        Assert.Equal(2, result.Errors.Count);
        Assert.Equal("NotFound", result.Errors[0].Code);
        Assert.Equal(123UL, Assert.Single(result.Errors[0].Items).ChrtId);
        Assert.Equal("StoreIsProcessing", result.Errors[1].Code);
        Assert.Empty(result.Errors[1].Items);
    }

    /// <summary>
    /// Проверяет обработку распространённых HTTP-ошибок
    /// </summary>
    [Theory]
    [InlineData(400, "{\"code\":\"SKUUploadDisabled\",\"message\":\"Use chrtId\"}", "SKUUploadDisabled")]
    [InlineData(406, "{\"code\":\"WarehouseStocksUpdateBlock\",\"message\":\"Blocked\"}", "WarehouseStocksUpdateBlock")]
    [InlineData(401, "{\"title\":\"unauthorized\",\"detail\":\"Invalid token\",\"code\":\"auth\"}", "auth")]
    [InlineData(403, "{\"title\":\"forbidden\",\"code\":\"category\"}", "category")]
    [InlineData(500, "Bad gateway", null)]
    [InlineData(404, "", null)]
    public async Task GetWarehousesAsync_HttpError_ReturnsFailure(int status, string body, string? code)
    {
        using var http = CreateClient((_, _) => Task.FromResult(JsonResponse((HttpStatusCode)status, body)));

        var client = new WbWarehousesClient(http, CreateOptions(), TimeProvider.System);
        var result = await client.GetWarehousesAsync(CancellationToken.None);

        Assert.Equal(WbFailureKind.Http, result.FailureKind);
        Assert.Equal(status, result.HttpStatusCode);
        Assert.Equal(code, Assert.Single(result.Errors).Code);
    }

    /// <summary>
    /// Проверяет разбор Retry-After и идентификатора запроса при ответе 429
    /// </summary>
    [Fact]
    public async Task GetWarehousesAsync_TooManyRequests_ReturnsRetryDelay()
    {
        using var http = CreateClient((_, _) =>
        {
            var response = JsonResponse(HttpStatusCode.TooManyRequests, """
                {"title":"too many requests","detail":"limited","requestId":"request-123"}
                """);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(5));
            return Task.FromResult(response);
        });

        var client = new WbWarehousesClient(http, CreateOptions(), TimeProvider.System);
        var result = await client.GetWarehousesAsync(CancellationToken.None);

        Assert.Equal(TimeSpan.FromSeconds(5), result.RetryAfter);
        Assert.Equal("request-123", Assert.Single(result.Errors).RequestId);
        Assert.Equal(429, result.HttpStatusCode);
    }

    /// <summary>
    /// Проверяет классификацию сетевой ошибки
    /// </summary>
    [Fact]
    public async Task GetWarehousesAsync_NetworkError_ReturnsNetworkFailure()
    {
        using var http = CreateClient((_, _) => throw new HttpRequestException("Test network error"));

        var client = new WbWarehousesClient(http, CreateOptions(), TimeProvider.System);
        var result = await client.GetWarehousesAsync(CancellationToken.None);

        Assert.Equal(WbFailureKind.Network, result.FailureKind);
        Assert.Null(result.HttpStatusCode);
    }

    /// <summary>
    /// Проверяет классификацию таймаута отдельно от отмены вызывающей стороны
    /// </summary>
    [Fact]
    public async Task GetWarehousesAsync_Timeout_ReturnsTimeoutFailure()
    {
        using var http = CreateClient((_, _) => throw new TaskCanceledException());

        var client = new WbWarehousesClient(http, CreateOptions(), TimeProvider.System);

        Assert.Equal(WbFailureKind.Timeout, (await client.GetWarehousesAsync(CancellationToken.None)).FailureKind);
    }

    /// <summary>
    /// Проверяет распространение отмены вызывающей стороны
    /// </summary>
    [Fact]
    public async Task GetWarehousesAsync_Cancelled_ThrowsCancellation()
    {
        using var http = CreateClient((_, _) => throw new InvalidOperationException());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var client = new WbWarehousesClient(http, CreateOptions(), TimeProvider.System);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetWarehousesAsync(cancellation.Token));
    }

    /// <summary>
    /// Проверяет отсутствие запроса, если токен не задан
    /// </summary>
    [Fact]
    public async Task GetWarehousesAsync_MissingToken_DoesNotSendRequest()
    {
        var options = CreateOptions();
        options.Value.MarketplaceToken = string.Empty;

        using var http = CreateClient((_, _) => throw new InvalidOperationException());

        var client = new WbWarehousesClient(http, options, TimeProvider.System);

        Assert.Equal(WbFailureKind.Configuration, (await client.GetWarehousesAsync(CancellationToken.None)).FailureKind);
    }

    /// <summary>
    /// Проверяет запрет отправки токена на незащищённый внешний HTTP-адрес
    /// </summary>
    [Fact]
    public async Task GetWarehousesAsync_InsecureAddress_DoesNotSendRequest()
    {
        using var http = CreateClient((_, _) => throw new InvalidOperationException(), "http://marketplace.example");

        var client = new WbWarehousesClient(http, CreateOptions(), TimeProvider.System);

        Assert.Equal(WbFailureKind.Configuration,(await client.GetWarehousesAsync(CancellationToken.None)).FailureKind);
    }

    /// <summary>
    /// Проверяет учёт серверного заголовка Wildberries о задержке повторной попытки
    /// </summary>
    [Fact]
    public async Task GetWarehousesAsync_WbRetryHeader_UsesLongestDelay()
    {
        using var http = CreateClient((_, _) =>
        {
            var response = JsonResponse(HttpStatusCode.TooManyRequests, "{}");
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
            response.Headers.TryAddWithoutValidation("X-Ratelimit-Retry", "7");
            return Task.FromResult(response);
        });

        var client = new WbWarehousesClient(http, CreateOptions(), TimeProvider.System);

        var result = await client.GetWarehousesAsync(CancellationToken.None);

        Assert.Equal(TimeSpan.FromSeconds(7), result.RetryAfter);
    }

    /// <summary>
    /// Проверяет регистрацию типизированных HTTP-клиентов в контейнере зависимостей
    /// </summary>
    [Fact]
    public void AddWildberriesClients_RegistersTypedClients()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Options.Create(new WbOptions
        {
            MarketplaceBaseUrl = "https://marketplace.example",
            ContentBaseUrl = "https://content.example",
            CommonBaseUrl = "https://common.example"
        }));

        services.AddWildberriesClients();

        using var provider = services.BuildServiceProvider();

        Assert.IsType<WbContentClient>(provider.GetRequiredService<IWbContentClient>());
        Assert.IsType<WbWarehousesClient>(provider.GetRequiredService<IWbWarehousesClient>());
        Assert.IsType<WbStocksClient>(provider.GetRequiredService<IWbStocksClient>());
    }

    /// <summary>
    /// Проверяет объединение идентичных записей одного chrtId
    /// без суммирования фактических остатков Wildberries
    /// </summary>
    [Theory]
    [InlineData(239)]
    [InlineData(0)]
    public async Task GetStocksAsync_IdenticalDuplicates_ReturnsSingleBalance( int amount)
    {
        var body = $$"""
        {
            "stocks": [
                {"chrtId":123,"amount":{{amount}}},
                {"chrtId":123,"amount":{{amount}}}
            ]
        }
        """;

        using var http = CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, body)));

        var client = new WbStocksClient(http, CreateOptions(), TimeProvider.System);

        var result = await client.GetStocksAsync(42, [123UL], CancellationToken.None);

        Assert.True(result.IsSuccess);

        var stock = Assert.Single(result.Data!);

        Assert.Equal(123UL, stock.ChrtId);
        Assert.Equal(amount, stock.Amount);
    }

    /// <summary>
    /// Проверяет отклонение неоднозначного ответа API,
    /// содержащего разные остатки одного chrtId
    /// </summary>
    [Fact]
    public async Task GetStocksAsync_ConflictingDuplicates_ReturnsError()
    {
        const string body = """
        {
            "stocks": [
                {"chrtId":123,"amount":239},
                {"chrtId":123,"amount":150}
            ]
        }
        """;

        using var http = CreateClient((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, body)));

        var client = new WbStocksClient(http, CreateOptions(), TimeProvider.System);

        var result = await client.GetStocksAsync(42, [123UL], CancellationToken.None);

        Assert.False(result.IsSuccess);

        Assert.Equal(WbFailureKind.InvalidResponse, result.FailureKind);

        Assert.Equal(200, result.HttpStatusCode);
        Assert.Null(result.Data);

        var error = Assert.Single(result.Errors);

        Assert.Contains("123", error.Message);
        Assert.Contains("239", error.Message);
        Assert.Contains("150", error.Message);
    }

    /// <summary>
    /// Формирует тестовые настройки с фиктивными токенами
    /// </summary>
    private static IOptions<WbOptions> CreateOptions() => Options.Create(new WbOptions
    {
        MarketplaceToken = "marketplace-test-token",
        ContentToken = "content-test-token"
    });

    /// <summary>
    /// Создаёт HTTP-клиент с подменным транспортом
    /// </summary>
    private static HttpClient CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send,
        string baseUrl = "https://marketplace.example") => new(new StubHttpMessageHandler(send)) { BaseAddress = new Uri(baseUrl) };

    /// <summary>
    /// Формирует HTTP-ответ с JSON-телом
    /// </summary>
    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>
    /// Формирует тестовую страницу карточек с необходимым количеством записей
    /// </summary>
    private static string CreatePage(int count, int firstId, int cursorId) =>
        JsonSerializer.Serialize(new
        {
            cards = Enumerable.Range(firstId, count).Select(id => new
            {
                sizes = new[] { new { chrtID = (ulong)id, skus = new[] { id.ToString("D5") } } }
            }),
            cursor = new { total = count, updatedAt = "2026-01-01T00:00:00Z", nmID = cursorId }
        });
}