using System.Collections.Concurrent;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StockSync.Application.Common.Interfaces;
using StockSync.Application.Common.Models.Wildberries;
using StockSync.Application.Common.Options;
using StockSync.Application.Features.Mapping;
using StockSync.Application.Features.Stocks;
using StockSync.Domain.Entities;
using StockSync.Domain.Enums;
using StockSync.Domain.Models;
using Xunit;

namespace StockSync.UnitTests.Application;

/// <summary>
/// Проверяет полный проход синхронизации с подменёнными HTTP-клиентами и репозиториями
/// </summary>
public sealed class SyncStocksCommandTests
{
    /// <summary>
    /// Проверяет сопоставление штрихкодов с chrtId, сохранение нулевых остатков и проверку результата записи
    /// </summary>
    [Fact]
    public async Task Normal_MapsBarcodeAndPreservesZeroAmount()
    {
        var fixture = new Fixture();

        fixture.SetMappings(("001", 7UL), ("002", 9UL));

        fixture.SetFile(Fresh(fixture, Row("001", 0), Row("002", 138, 3)));

        fixture.Stocks.GetStocksAsync(10, Arg.Any<IReadOnlyCollection<ulong>>(),
            Arg.Any<CancellationToken>()).Returns(Success<IReadOnlyList<StockBalance>>([Balance(7, 0), Balance(9, 138)]));

        var run = await fixture.ExecuteAsync();

        Assert.Equal(SyncMode.Normal, run.Mode);
        Assert.True(run.Success);
        Assert.Equal(2, run.UpdatedCount);
        Assert.Equal(1, run.Attempts);
        Assert.NotNull(run.FinishedAt);
        Assert.Empty(fixture.SavedFailures);

        await fixture.Stocks.Received(1).UpdateStocksAsync(
            10,
            Arg.Is<IReadOnlyCollection<StockBalance>>(stocks => stocks.Count == 2 &&
                stocks.Any(stock => stock.ChrtId == 7 && stock.Amount == 0) &&
                stocks.Any(stock => stock.ChrtId == 9 && stock.Amount == 138)),
            Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет Fallback для отсутствующего или устаревшего файла и дедупликацию chrtId
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Fallback_UsesCachedUniqueSizes(bool missing)
    {
        var fixture = new Fixture();
        fixture.Options.VerifyAfterWrite = false;
        fixture.SetMappings(("001", 7UL), ("002", 7UL), ("003", 9UL));
        fixture.SetFile(missing ? new ParseResult { Status = StockFileReadStatus.NotFound } :
            new ParseResult
            {
                Status = StockFileReadStatus.Success,
                FileModifiedAt = fixture.Clock.GetUtcNow().AddMinutes(-61),
                Rows = [Row("001", 100)]
            });

        var run = await fixture.ExecuteAsync();

        Assert.Equal(SyncMode.Fallback, run.Mode);
        Assert.True(run.Success);
        Assert.Equal(2, run.UpdatedCount);
        await fixture.Stocks.Received(1).UpdateStocksAsync(10,
            Arg.Is<IReadOnlyCollection<StockBalance>>(stocks =>
                stocks.Count == 2 && stocks.All(stock => stock.Amount == 1) &&
                stocks.Any(stock => stock.ChrtId == 7) && stocks.Any(stock => stock.ChrtId == 9)),
            Arg.Any<CancellationToken>());
        await fixture.Sender.DidNotReceive().Send(Arg.Any<RefreshMappingCommand>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет, что ровно 60 минут не считаются превышением порога устаревания
    /// </summary>
    [Fact]
    public async Task FileAge_ExactlyThresholdRemainsNormal()
    {
        var fixture = new Fixture();
        fixture.Options.VerifyAfterWrite = false;
        fixture.SetMappings(("001", 7UL));
        fixture.SetFile(new ParseResult
        {
            Status = StockFileReadStatus.Success,
            FileModifiedAt = fixture.Clock.GetUtcNow().AddMinutes(-60),
            Rows = [Row("001", 42)]
        });

        var run = await fixture.ExecuteAsync();

        Assert.Equal(SyncMode.Normal, run.Mode);
        await fixture.Stocks.Received(1).UpdateStocksAsync(10, Arg.Is<IReadOnlyCollection<StockBalance>>(stocks => stocks.Single().Amount == 42),
            Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет, что ошибка доступа или свежий неверный формат не вызывают массовую запись
    /// </summary>
    [Theory]
    [InlineData(StockFileReadStatus.ReadFailed)]
    [InlineData(StockFileReadStatus.InvalidFormat)]
    public async Task InvalidOrUnreadableFile_DoesNotFallback(StockFileReadStatus status)
    {
        var fixture = new Fixture();
        fixture.SetMappings(("001", 7UL));
        fixture.SetFile(new ParseResult
        {
            Status = status, ErrorMessage = "Файл недоступен или имеет неверный формат.",
            FileModifiedAt = status == StockFileReadStatus.ReadFailed
                ? fixture.Clock.GetUtcNow().AddHours(-2) : fixture.Clock.GetUtcNow()
        });

        var run = await fixture.ExecuteAsync();

        Assert.Equal(SyncMode.Normal, run.Mode);
        Assert.False(run.Success);
        await fixture.Stocks.DidNotReceive().UpdateStocksAsync(Arg.Any<long>(), Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет, что свежий файл без строк не приводит к массовому Fallback
    /// </summary>
    [Fact]
    public async Task EmptyFreshFile_DoesNotWriteStocks()
    {
        var fixture = new Fixture();
        fixture.SetMappings(("001", 7UL));
        fixture.SetFile(Fresh(fixture));

        var run = await fixture.ExecuteAsync();

        Assert.True(run.Success);
        Assert.Equal(SyncMode.Normal, run.Mode);
        Assert.Equal(0, run.UpdatedCount);
        await fixture.Stocks.DidNotReceive().UpdateStocksAsync(Arg.Any<long>(), Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет суммирование остатков разных штрихкодов одного размера и исключение неизвестных штрихкодов
    /// </summary>
    [Fact]
    public async Task Normal_AggregatesSizesAndSkipsUnmappedBarcodes()
    {
        var fixture = new Fixture();

        fixture.Options.VerifyAfterWrite = false;
        fixture.SetMappings(("001", 7UL), ("002", 7UL), ("003", 9UL));
        fixture.SetFile(Fresh(fixture, Row("001", 3), Row("002", 4, 3), Row("003", 5, 4), Row("004", 6, 5)));

        var run = await fixture.ExecuteAsync();

        Assert.False(run.Success);
        Assert.Equal(2, run.UpdatedCount);
        Assert.Equal(1, run.FailedCount);

        var failure = Assert.Single(fixture.SavedFailures);

        Assert.Equal(FailureReason.ProductMappingNotFound, failure.Reason);

        Assert.Equal("004", failure.Barcode);

        await fixture.Stocks.Received(1).UpdateStocksAsync(10, Arg.Is<IReadOnlyCollection<StockBalance>>(stocks => stocks.Count == 2 && stocks.Any(stock => 
            stock.ChrtId == 7 && stock.Amount == 7) && stocks.Any(stock => stock.ChrtId == 9 && stock.Amount == 5)), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет суммирование остатков одного размера с учётом нулевых и максимально допустимых значений
    /// </summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 7, 7)]
    [InlineData(15, 15, 30)]
    [InlineData(50000, 50000, 100000)]
    public async Task Normal_AggregatesAmountsByChrtId(int firstAmount, int secondAmount, int expectedAmount)
    {
        var fixture = new Fixture();

        fixture.SetMappings(("001", 7UL), ("002", 7UL));
        fixture.SetFile(Fresh(fixture, Row("001", firstAmount), Row("002", secondAmount, 3)));
        fixture.Stocks.GetStocksAsync(10, Arg.Any<IReadOnlyCollection<ulong>>(), 
            Arg.Any<CancellationToken>()).Returns(Success<IReadOnlyList<StockBalance>>([Balance(7, expectedAmount)]));

        var run = await fixture.ExecuteAsync();

        Assert.True(run.Success);
        Assert.Equal(SyncMode.Normal, run.Mode);
        Assert.Equal(1, run.UpdatedCount);
        Assert.Equal(0, run.FailedCount);

        Assert.Empty(fixture.SavedFailures);

        await fixture.Stocks.Received(1).UpdateStocksAsync(10, Arg.Is<IReadOnlyCollection<StockBalance>>(stocks => stocks.Count == 1 && 
            stocks.Any(stock => stock.ChrtId == 7 && stock.Amount == expectedAmount)), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет исключение агрегированной позиции при превышении максимально допустимого остатка
    /// </summary>
    [Fact]
    public async Task Normal_AggregatedAmountExceedsLimit_ReportsFailures()
    {
        var fixture = new Fixture();

        fixture.Options.VerifyAfterWrite = false;
        fixture.SetMappings(("001", 7UL), ("002", 7UL), ("003", 9UL));
        fixture.SetFile(Fresh(fixture, Row("001", 70000), Row("002", 50000, 3), Row("003", 25, 4)));

        var run = await fixture.ExecuteAsync();

        Assert.False(run.Success);
        Assert.Equal(1, run.UpdatedCount);
        Assert.Equal(2, run.FailedCount);

        Assert.Equal(2, fixture.SavedFailures.Count);

        Assert.All(fixture.SavedFailures, failure =>
        {
            Assert.Equal(FailureReason.AmountLimitExceeded, failure.Reason);

            Assert.Equal(7UL, failure.ChrtId);
            Assert.Contains("120000", failure.Details);
        });

        await fixture.Stocks.Received(1).UpdateStocksAsync(10, Arg.Is<IReadOnlyCollection<StockBalance>>(stocks => stocks.Count == 1 &&
            stocks.Any(stock => stock.ChrtId == 9 && stock.Amount == 25)), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет обновление пустого кэша перед отправкой остатков
    /// </summary>
    [Fact]
    public async Task EmptyCache_RefreshesBeforeSending()
    {
        var fixture = new Fixture();
        fixture.Options.VerifyAfterWrite = false;
        fixture.SetFile(Fresh(fixture, Row("001", 5)));
        fixture.Mappings.GetAllAsync(Arg.Any<CancellationToken>()).Returns([], 
            [
                new ProductMapping { Barcode = "001", ChrtId = 7, UpdatedAt = fixture.Clock.GetUtcNow() }
            ]);
        fixture.Sender.Send(Arg.Any<RefreshMappingCommand>(), Arg.Any<CancellationToken>()).Returns(
            new MappingRefreshResult { Response = Success(), MappingCount = 1 });

        var run = await fixture.ExecuteAsync();

        Assert.True(run.Success);
        Assert.Equal(1, run.UpdatedCount);
        await fixture.Sender.Received(1).Send(Arg.Any<RefreshMappingCommand>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет отсутствие записи, если не удалось получить актуальный каталог
    /// </summary>
    [Fact]
    public async Task MappingRefreshFailure_DoesNotSendStocks()
    {
        var fixture = new Fixture();
        fixture.SetFile(Fresh(fixture, Row("001", 5)));
        fixture.Sender.Send(Arg.Any<RefreshMappingCommand>(), Arg.Any<CancellationToken>()).Returns(
            new MappingRefreshResult { Response = new WbResult { FailureKind = WbFailureKind.Network } });

        var run = await fixture.ExecuteAsync();

        Assert.False(run.Success);
        await fixture.Stocks.DidNotReceive().UpdateStocksAsync(Arg.Any<long>(), Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет невозможность Fallback с пустым каталогом и отсутствие пустого PUT
    /// </summary>
    [Fact]
    public async Task FallbackWithoutMappings_DoesNotSendEmptyBatch()
    {
        var fixture = new Fixture();
        fixture.SetFile(new ParseResult { Status = StockFileReadStatus.NotFound });
        fixture.Sender.Send(Arg.Any<RefreshMappingCommand>(), Arg.Any<CancellationToken>()).Returns(new MappingRefreshResult { Response = Success() });

        var run = await fixture.ExecuteAsync();

        Assert.Equal(SyncMode.Fallback, run.Mode);
        Assert.False(run.Success);
        await fixture.Stocks.DidNotReceive().UpdateStocksAsync(Arg.Any<long>(), Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет, что при нескольких складах без явной настройки запись не выполняется
    /// </summary>
    [Fact]
    public async Task MultipleWarehouses_RequiresExplicitSelection()
    {
        var fixture = new Fixture();
        fixture.SetMappings(("001", 7UL));
        fixture.SetFile(Fresh(fixture, Row("001", 5)));
        fixture.Warehouses.GetWarehousesAsync(Arg.Any<CancellationToken>()).Returns(Success<IReadOnlyList<WarehouseInfo>>([Warehouse(10), Warehouse(20)]));

        var run = await fixture.ExecuteAsync();

        Assert.False(run.Success);
        await fixture.Stocks.DidNotReceive().UpdateStocksAsync(Arg.Any<long>(), Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет использование настроенного FBS-склада вместо случайного выбора
    /// </summary>
    [Fact]
    public async Task ConfiguredWarehouse_IsUsed()
    {
        var fixture = new Fixture();
        fixture.Options.VerifyAfterWrite = false;
        fixture.WarehouseOptions.WarehouseId = 20;
        fixture.SetMappings(("001", 7UL));
        fixture.SetFile(Fresh(fixture, Row("001", 5)));
        fixture.Warehouses.GetWarehousesAsync(Arg.Any<CancellationToken>()).Returns(Success<IReadOnlyList<WarehouseInfo>>([Warehouse(10), Warehouse(20)]));

        var run = await fixture.ExecuteAsync();

        Assert.True(run.Success);
        await fixture.Stocks.Received(1).UpdateStocksAsync(20, Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет разбиение 3000 позиций на три батча и фактическую одновременность двух батчей
    /// </summary>
    [Fact]
    public async Task Batches_RunInParallelWithBoundedConcurrency()
    {
        var fixture = new Fixture();
        fixture.Options.VerifyAfterWrite = false;
        fixture.Options.BatchSize = 1000;
        fixture.Options.MaxParallelism = 2;
        fixture.SetMappings([.. Enumerable.Range(1, 3000).Select(id => (id.ToString(), (ulong)id))]);
        fixture.SetFile(Fresh(fixture, [.. Enumerable.Range(1, 3000).Select(id => Row(id.ToString(), 2, id + 1))]));
        var entered = 0;
        var active = 0;
        var sizes = new ConcurrentBag<int>();
        var overlaps = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Stocks.UpdateStocksAsync(10, Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                sizes.Add(call.Arg<IReadOnlyCollection<StockBalance>>().Count);
                var concurrent = Interlocked.Increment(ref active);
                Assert.InRange(concurrent, 1, 2);
                try
                {
                    if (Interlocked.Increment(ref entered) == 2)
                        overlaps.TrySetResult();

                    await overlaps.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    return Success();
                }
                finally
                {
                    Interlocked.Decrement(ref active);
                }
            });

        var run = await fixture.ExecuteAsync();

        Assert.True(run.Success);
        Assert.Equal(3000, run.UpdatedCount);
        Assert.Equal(3, sizes.Count);
        Assert.All(sizes, size => Assert.Equal(1000, size));
        Assert.True(overlaps.Task.IsCompletedSuccessfully);
    }

    /// <summary>
    /// Проверяет повтор с перечитыванием изменений CSV и повторной отправкой всех актуальных позиций
    /// </summary>
    [Fact]
    public async Task TransientError_RereadsAndSendsUpdatedSnapshot()
    {
        var fixture = new Fixture();
        fixture.Options.VerifyAfterWrite = false;
        fixture.Options.OnceMaxAttempts = 2;
        fixture.SetMappings(("001", 7UL), ("002", 9UL));
        fixture.Reader.ReadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Fresh(fixture, Row("001", 5), Row("002", 6, 3)),
            Fresh(fixture, Row("001", 8), Row("002", 9, 3)));
        fixture.Stocks.UpdateStocksAsync(10, Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>())
            .Returns(new WbResult { FailureKind = WbFailureKind.Http, HttpStatusCode = 429 }, Success());

        var run = await fixture.ExecuteAsync();

        Assert.True(run.Success);
        Assert.Equal(2, run.Attempts);
        Assert.Equal(2, run.UpdatedCount);
        Assert.Empty(fixture.SavedFailures);
        await fixture.Reader.Received(2).ReadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await fixture.Stocks.Received(1).UpdateStocksAsync(10,
            Arg.Is<IReadOnlyCollection<StockBalance>>(stocks =>
                stocks.Count == 2 && stocks.Any(stock => stock.ChrtId == 7 && stock.Amount == 8) &&
                stocks.Any(stock => stock.ChrtId == 9 && stock.Amount == 9)),
            Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет повтор остальных позиций после HTTP 409 и исключение явно указанного постоянного отказа
    /// </summary>
    [Fact]
    public async Task PermanentConflict_ExcludesOnlySpecifiedSizeOnRetry()
    {
        var fixture = new Fixture();
        fixture.Options.VerifyAfterWrite = false;
        fixture.Options.OnceMaxAttempts = 2;
        fixture.SetMappings(("001", 7UL), ("002", 9UL));
        fixture.SetFile(Fresh(fixture, Row("001", 5), Row("002", 6, 3)));
        fixture.Stocks.UpdateStocksAsync(10, Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>())
            .Returns(new WbResult
            {
                FailureKind = WbFailureKind.Http,
                HttpStatusCode = 409,
                Errors = [new WbError
                {
                    Code = "NotFound", Message = "Товар не найден", RequestId = "request-1",
                    Items = [new WbErrorItem { ChrtId = 7 }]
                }]
            }, Success());

        var run = await fixture.ExecuteAsync();

        Assert.False(run.Success);
        Assert.Equal(2, run.Attempts);
        Assert.Equal(1, run.UpdatedCount);
        var failure = Assert.Single(fixture.SavedFailures);
        Assert.Equal(FailureReason.PermanentProductError, failure.Reason);
        Assert.Equal(7UL, failure.ChrtId);
        Assert.Equal("request-1", failure.RequestId);
        await fixture.Stocks.Received(1).UpdateStocksAsync(10,
            Arg.Is<IReadOnlyCollection<StockBalance>>(stocks =>
                stocks.Count == 1 && stocks.Single().ChrtId == 9),
            Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет сохранение ошибки несовпадения фактического остатка.
    /// </summary>
    [Fact]
    public async Task VerificationMismatch_IsNotCountedAsUpdated()
    {
        var fixture = new Fixture();
        fixture.SetMappings(("001", 7UL), ("002", 9UL));
        fixture.SetFile(Fresh(fixture, Row("001", 5), Row("002", 6, 3)));
        fixture.Stocks.GetStocksAsync(10, Arg.Any<IReadOnlyCollection<ulong>>(), Arg.Any<CancellationToken>())
            .Returns(Success<IReadOnlyList<StockBalance>>([Balance(7, 5), Balance(9, 0)]));

        var run = await fixture.ExecuteAsync();

        Assert.False(run.Success);
        Assert.Equal(1, run.UpdatedCount);
        Assert.Equal(1, run.FailedCount);
        Assert.Equal(FailureReason.StockVerificationFailed, Assert.Single(fixture.SavedFailures).Reason);
    }

    /// <summary>
    /// Проверяет конечное количество попыток в режиме --once при повторяющемся отказе
    /// </summary>
    [Fact]
    public async Task Once_StopsAfterConfiguredNumberOfAttempts()
    {
        var fixture = new Fixture();
        fixture.Options.VerifyAfterWrite = false;
        fixture.Options.OnceMaxAttempts = 2;
        fixture.SetMappings(("001", 7UL));
        fixture.SetFile(Fresh(fixture, Row("001", 5)));
        fixture.Stocks.UpdateStocksAsync(10, Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>())
            .Returns(new WbResult { FailureKind = WbFailureKind.Network });

        var run = await fixture.ExecuteAsync();

        Assert.False(run.Success);
        Assert.Equal(2, run.Attempts);
        await fixture.Reader.Received(2).ReadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.NotNull(run.FinishedAt);
    }

    /// <summary>
    /// Создаёт успешный результат операции без данных
    /// </summary>
    private static WbResult Success() => new() { FailureKind = WbFailureKind.None };

    /// <summary>
    /// Создаёт успешный результат операции с данными
    /// </summary>
    private static WbResult<T> Success<T>(T data) => new() { FailureKind = WbFailureKind.None, Data = data };

    /// <summary>
    /// Создаёт свежий снимок CSV
    /// </summary>
    private static ParseResult Fresh(Fixture fixture, params StockRow[] rows) => new()
    {
        Status = StockFileReadStatus.Success, FileModifiedAt = fixture.Clock.GetUtcNow(), Rows = rows
    };

    /// <summary>
    /// Создаёт строку CSV
    /// </summary>
    private static StockRow Row(string barcode, int amount, int line = 2) =>
        new() { Barcode = barcode, Amount = amount, LineNumber = line };

    /// <summary>
    /// Создаёт модель остатка WB
    /// </summary>
    private static StockBalance Balance(ulong id, int amount) => new() { ChrtId = id, Amount = amount };

    /// <summary>
    /// Создаёт доступный склад FBS
    /// </summary>
    private static WarehouseInfo Warehouse(long id) => new() { Id = id, Name = $"Склад {id}", DeliveryType = 1 };

    /// <summary>
    /// Фиксирует время для воспроизводимых проверок возраста файла
    /// </summary>
    private sealed class FixedClock : TimeProvider
    {
        /// <summary>
        /// Возвращает фиксированное текущее время
        /// </summary>
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    }

    /// <summary>
    /// Содержит независимые подменённые зависимости одного тестового прохода
    /// </summary>
    private sealed class Fixture
    {
        /// <summary>
        /// Читатель CSV
        /// </summary>
        public IStockFileReader Reader { get; } = Substitute.For<IStockFileReader>();

        /// <summary>
        /// Репозиторий сопоставлений
        /// </summary>
        public IProductMappingRepository Mappings { get; } = Substitute.For<IProductMappingRepository>();

        /// <summary>
        /// Репозиторий проходов
        /// </summary>
        public ISyncRunRepository Runs { get; } = Substitute.For<ISyncRunRepository>();

        /// <summary>
        /// Репозиторий ошибок
        /// </summary>
        public ISyncFailureRepository Failures { get; } = Substitute.For<ISyncFailureRepository>();

        /// <summary>
        /// Клиент складов
        /// </summary>
        public IWbWarehousesClient Warehouses { get; } = Substitute.For<IWbWarehousesClient>();

        /// <summary>
        /// Клиент остатков
        /// </summary>
        public IWbStocksClient Stocks { get; } = Substitute.For<IWbStocksClient>();

        /// <summary>
        /// Диспетчер MediatR
        /// </summary>
        public ISender Sender { get; } = Substitute.For<ISender>();

        /// <summary>
        /// Настройки с одной попыткой по умолчанию для быстрых тестов
        /// </summary>
        public SyncOptions Options { get; } = new() { OnceMaxAttempts = 1, RetryMaxDelaySeconds = 1 };

        /// <summary>
        /// Настройки склада
        /// </summary>
        public WarehouseSelectionOptions WarehouseOptions { get; } = new();

        /// <summary>
        /// Источник фиксированного времени
        /// </summary>
        public TimeProvider Clock { get; } = new FixedClock();

        /// <summary>
        /// Последний набор сохранённых ошибок
        /// </summary>
        public IReadOnlyCollection<SyncFailure> SavedFailures { get; private set; } = [];

        /// <summary>
        /// Настраивает стандартные успешные ответы подменённых зависимостей
        /// </summary>
        public Fixture()
        {
            Runs.AddAsync(Arg.Any<SyncRun>(), Arg.Any<CancellationToken>()).Returns(1L);
            Runs.UpdateAsync(Arg.Any<SyncRun>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
            Mappings.GetAllAsync(Arg.Any<CancellationToken>()).Returns([]);
            Failures.ReplaceForRunAsync(1, Arg.Any<IReadOnlyCollection<SyncFailure>>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    SavedFailures = [.. call.Arg<IReadOnlyCollection<SyncFailure>>()];
                    return Task.CompletedTask;
                });
            Warehouses.GetWarehousesAsync(Arg.Any<CancellationToken>()).Returns(Success<IReadOnlyList<WarehouseInfo>>([Warehouse(10)]));
            Stocks.UpdateStocksAsync(Arg.Any<long>(), Arg.Any<IReadOnlyCollection<StockBalance>>(), Arg.Any<CancellationToken>()).Returns(Success());
        }

        /// <summary>
        /// Настраивает свежий кэш сопоставлений.
        /// </summary>
        public void SetMappings(params (string Barcode, ulong ChrtId)[] pairs)
        {
            Mappings.GetAllAsync(Arg.Any<CancellationToken>()).Returns(
                [.. pairs.Select(pair => new ProductMapping
                {
                    Barcode = pair.Barcode, ChrtId = pair.ChrtId, UpdatedAt = Clock.GetUtcNow()
                })]);
        }

        /// <summary>
        /// Настраивает результат чтения файла
        /// </summary>
        public void SetFile(ParseResult result)
        {
            Reader.ReadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(result);
        }

        /// <summary>
        /// Выполняет команду с подменёнными зависимостями
        /// </summary>
        public Task<SyncRun> ExecuteAsync(CancellationToken cancellationToken = default)
        {
            var handler = new SyncStocksCommandHandler(Reader, Mappings, Runs, Failures, Warehouses,
                Stocks, Sender, Microsoft.Extensions.Options.Options.Create(Options),
                Microsoft.Extensions.Options.Options.Create(WarehouseOptions), Clock,
                NullLogger<SyncStocksCommandHandler>.Instance);
            return handler.Handle(new SyncStocksCommand { FilePath = "stocks.csv", RunOnce = true }, cancellationToken);
        }
    }
}