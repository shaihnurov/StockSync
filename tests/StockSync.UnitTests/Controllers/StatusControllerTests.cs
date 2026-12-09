using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using StockSync.API.Contracts.Status;
using StockSync.API.Controllers.V1;
using StockSync.Application.Common.Options;
using StockSync.Application.Features.Status;
using StockSync.Domain.Entities;
using StockSync.Domain.Enums;

namespace StockSync.UnitTests.Controllers;

/// <summary>
/// Проверяет формирование ответов API мониторинга
/// </summary>
public sealed class StatusControllerTests
{
    /// <summary>
    /// Текущее время для тестирования состояния файла
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Проверяет получение статуса до первого запуска
    /// </summary>
    [Fact]
    public async Task Get_ReturnsEmptyStatus_WhenNoRunsExist()
    {
        var controller = CreateController(new SyncStatus());

        var result = await controller.GetAsync(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var status = Assert.IsType<StatusResponse>(ok.Value);

        Assert.Null(status.RunId);
        Assert.Null(status.Success);
        Assert.Null(status.IsFileStale);
        Assert.Empty(status.Failures);
        Assert.Equal(0, status.UpdatedCount);
    }

    /// <summary>
    /// Проверяет определение устаревания файла на основании времени последнего изменения
    /// </summary>
    [Theory]
    [InlineData(60, false)]
    [InlineData(61, true)]
    public async Task Get_ReturnsCorrectFileFreshness(int ageMinutes, bool expected)
    {
        var controller = CreateController(new SyncStatus
        {
            Run = new SyncRun
            {
                Id = 1,
                StartedAt = Now,
                Mode = SyncMode.Normal,
                FileModifiedAt = Now.AddMinutes(-ageMinutes)
            }
        });

        var result = await controller.GetAsync(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var status = Assert.IsType<StatusResponse>(ok.Value);

        Assert.Equal(expected, status.IsFileStale);
        Assert.Equal("Normal", status.Mode);
    }

    /// <summary>
    /// Проверяет сохранение точности идентификатора UInt64 при преобразовании ответа
    /// </summary>
    [Fact]
    public async Task Get_PreservesUInt64AndFailureDetails()
    {
        var controller = CreateController(new SyncStatus
        {
            Run = new SyncRun
            {
                Id = 1,
                StartedAt = Now,
                FinishedAt = Now,
                Success = false,
                FailedCount = 1
            },

            Failures =
            [
                new SyncFailure
                {
                    Barcode = "000123",
                    ChrtId = ulong.MaxValue,
                    Reason = FailureReason.PermanentProductError,
                    Details = "Ошибка товара",
                    HttpStatus = 409,
                    RequestId = "request-123"
                }
            ]
        });

        var result = await controller.GetAsync(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var status = Assert.IsType<StatusResponse>(ok.Value);

        var failure = Assert.Single(status.Failures);

        Assert.Equal("000123", failure.Barcode);
        Assert.Equal("18446744073709551615", failure.ChrtId);
        Assert.Equal("PermanentProductError", failure.Reason);
        Assert.Equal(409, failure.HttpStatus);
        Assert.Equal("request-123", failure.RequestId);
    }

    /// <summary>
    /// Проверяет HTTP-код результата последнего прохода
    /// </summary>
    [Theory]
    [InlineData(true, StatusCodes.Status200OK)]
    [InlineData(false, StatusCodes.Status503ServiceUnavailable)]
    [InlineData(null, StatusCodes.Status503ServiceUnavailable)]
    public async Task Check_ReturnsExpectedStatusCode(bool? success, int expectedCode)
    {
        var controller = CreateController(new SyncStatus
        {
            Run = new SyncRun
            {
                Id = 1,
                StartedAt = Now,
                FinishedAt = success.HasValue ? Now : null,
                Success = success
            }
        });

        var result = await controller.CheckAsync(CancellationToken.None);

        var response = Assert.IsType<ObjectResult>(result.Result, exactMatch: false);
        Assert.Equal(expectedCode, response.StatusCode);
    }

    /// <summary>
    /// Проверяет результат проверки до первого прохода
    /// </summary>
    [Fact]
    public async Task Check_ReturnsUnavailable_WhenNoRunsExist()
    {
        var controller = CreateController(new SyncStatus());

        var result = await controller.CheckAsync(CancellationToken.None);

        var response = Assert.IsType<ObjectResult>(result.Result, exactMatch: false);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, response.StatusCode);
    }

    /// <summary>
    /// Создаёт контроллер с подменённым отправителем MediatR и управляемым источником времени
    /// </summary>
    private static StatusController CreateController(SyncStatus status)
    {
        var sender = Substitute.For<ISender>();

        sender.Send(Arg.Any<GetStatusQuery>(), Arg.Any<CancellationToken>()).Returns(status);

        return new StatusController(sender, 
            Options.Create(new SyncOptions
            {
                StaleAfterMinutes = 60
            }), new FakeTimeProvider(Now));
    }
}