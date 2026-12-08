using FluentValidation;
using MediatR;
using StockSync.Application.Common.Behaviors;
using StockSync.Application.Features.Stocks;
using Xunit;

namespace StockSync.UnitTests.Application;

/// <summary>
/// Проверяет валидатор команды и поведение валидации MediatR
/// </summary>
public sealed class ValidationTests
{
    /// <summary>
    /// Проверяет отклонение пустого пути и пути с нулевым символом
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("stocks\0.csv")]
    public async Task Validator_RejectsInvalidPaths(string path)
    {
        var result = await new SyncStocksCommandValidator().ValidateAsync(new SyncStocksCommand { FilePath = path });
        Assert.False(result.IsValid);
    }

    /// <summary>
    /// Проверяет, что существование файла не является условием валидации
    /// </summary>
    [Fact]
    public async Task Validator_AllowsMissingFile()
    {
        var result = await new SyncStocksCommandValidator().ValidateAsync(new SyncStocksCommand { FilePath = "missing/stocks.csv" });
        Assert.True(result.IsValid);
    }

    /// <summary>
    /// Проверяет, что невалидный запрос не доходит до обработчика
    /// </summary>
    [Fact]
    public async Task Behavior_DoesNotInvokeHandlerForInvalidRequest()
    {
        var behavior = new ValidationBehavior<SyncStocksCommand, int>([new SyncStocksCommandValidator()]);
        var called = false;
        Task<int> next(CancellationToken _ = default)
        {
            called = true;
            return Task.FromResult(1);
        }

        await Assert.ThrowsAsync<ValidationException>(() => behavior.Handle(new SyncStocksCommand { FilePath = "" }, next, CancellationToken.None));
        Assert.False(called);
    }

    /// <summary>
    /// Проверяет передачу корректного запроса следующему обработчику
    /// </summary>
    [Fact]
    public async Task Behavior_ReturnsHandlerResult()
    {
        var behavior = new ValidationBehavior<SyncStocksCommand, int>([new SyncStocksCommandValidator()]);
        var result = await behavior.Handle(new SyncStocksCommand { FilePath = "stocks.csv" }, _ => Task.FromResult(42), CancellationToken.None);
        Assert.Equal(42, result);
    }
}