using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using StockSync.Application.Common.Interfaces;
using StockSync.Application.Common.Models.Wildberries;
using StockSync.Application.Common.Options;
using StockSync.Application.Features.Mapping;
using StockSync.Domain.Entities;
using StockSync.Domain.Enums;
using StockSync.Domain.Models;
using System.Collections.Concurrent;

namespace StockSync.Application.Features.Stocks;

/// <summary>
/// Оркестрирует чтение файла, выбор склада, сопоставление товаров, отправку и повторы
/// </summary>
public sealed class SyncStocksCommandHandler(IStockFileReader reader, IProductMappingRepository mappings, ISyncRunRepository runs, 
    ISyncFailureRepository failures, IWbWarehousesClient warehouses, IWbStocksClient stocks, ISender sender, IOptions<SyncOptions> options,
    IOptions<WarehouseSelectionOptions> warehouseOptions, TimeProvider clock, ILogger<SyncStocksCommandHandler> logger) : IRequestHandler<SyncStocksCommand, SyncRun>
{
    /// <summary>
    /// Максимальный допустимый суммарный остаток одного размера товара Wildberries
    /// </summary>
    private const int MaxStockAmount = 100000;

    /// <summary>
    /// Репозиторий сопоставлений
    /// </summary>
    private readonly IProductMappingRepository _mappings = mappings;

    /// <summary>
    /// Настройки синхронизации
    /// </summary>
    private readonly SyncOptions _options = options.Value;

    /// <summary>
    /// Настройки выбора склада
    /// </summary>
    private readonly WarehouseSelectionOptions _warehouseOptions = warehouseOptions.Value;

    /// <summary>
    /// Создаёт запись прохода, выполняет попытки по политике Polly и сохраняет итог
    /// </summary>
    public async Task<SyncRun> Handle(SyncStocksCommand request, CancellationToken cancellationToken)
    {
        var run = new SyncRun { StartedAt = clock.GetUtcNow() };
        run.Id = await runs.AddAsync(run, cancellationToken);

        // Постоянные ошибки действуют только в текущем проходе и для того же склада
        var permanent = new Dictionary<(long WarehouseId, ulong ChrtId), SyncFailure>();
        var ambiguous = new HashSet<string>(StringComparer.Ordinal);

        using var deadline = new CancellationTokenSource(request.RunOnce ? TimeSpan.FromSeconds(_options.OnceTimeoutSeconds) 
            : Timeout.InfiniteTimeSpan, clock);

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);

        try
        {
            var pipeline = BuildRetryPipeline(request.RunOnce);

            var result = await pipeline.ExecuteAsync<SyncAttemptResult>(async token =>
            {
                run.Attempts++;
                // До завершения новой попытки сохраняем результаты предыдущей
                await runs.UpdateAsync(run, token);
                logger.LogInformation("Синхронизация {RunId}, попытка {Attempt}", run.Id, run.Attempts);

                var attemptMetadata = new SyncRun();
                var attempt = await ExecuteAttemptAsync(request, attemptMetadata, permanent, ambiguous, token);
                run.Mode = attemptMetadata.Mode;
                run.FileModifiedAt = attemptMetadata.FileModifiedAt;
                await SaveAttemptAsync(run, attempt, token);
                return attempt;
            }, linked.Token);

            run.Success = result.IsSuccess;
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            run.Success = false;
            run.LastError = cancellationToken.IsCancellationRequested ? "Синхронизация отменена" : "Истекло время выполнения режима --once";
            await FinishAsync(run);
            cancellationToken.ThrowIfCancellationRequested();
            return run;
        }
        catch (Exception exception)
        {
            run.Success = false;
            run.LastError = $"Неожиданная ошибка синхронизации: {exception.GetType().Name}";
            logger.LogError("Проход {RunId} прерван: {ErrorType}", run.Id, exception.GetType().Name);
            await FinishAsync(run);
            throw;
        }

        await FinishAsync(run);
        return run;
    }

    /// <summary>
    /// Настраивает повторы результата всей попытки, а не отдельных HTTP-запросов
    /// </summary>
    private ResiliencePipeline<SyncAttemptResult> BuildRetryPipeline(bool once)
    {
        var builder = new ResiliencePipelineBuilder<SyncAttemptResult> { TimeProvider = clock };
        var retries = once ? _options.OnceMaxAttempts - 1 : int.MaxValue;

        if (retries <= 0)
            return builder.Build();

        return builder.AddRetry(new RetryStrategyOptions<SyncAttemptResult>
        {
            MaxRetryAttempts = retries,
            ShouldHandle = new PredicateBuilder<SyncAttemptResult>().HandleResult(result => result.ShouldRetry),
            DelayGenerator = args =>
            {
                // Случайная составляющая уменьшает совпадение повторов; серверный минимум не обрезается
                var seconds = Math.Min(_options.RetryMaxDelaySeconds, Math.Pow(2, Math.Min(args.AttemptNumber, 10)) * (0.75 + Random.Shared.NextDouble() * 0.5));
                var local = TimeSpan.FromSeconds(seconds);
                var server = args.Outcome.Result?.RetryAfter ?? TimeSpan.Zero;
                return ValueTask.FromResult<TimeSpan?>(server > local ? server : local);
            },
            OnRetry = args =>
            {
                logger.LogWarning("Повтор синхронизации через {Delay}", args.RetryDelay);
                return default;
            }
        }).Build();
    }

    /// <summary>
    /// Выполняет одну попытку с новым чтением файла и актуальным выбором режима
    /// </summary>
    private async Task<SyncAttemptResult> ExecuteAttemptAsync(SyncStocksCommand request, SyncRun run,
        Dictionary<(long WarehouseId, ulong ChrtId), SyncFailure> permanent,
        HashSet<string> ambiguous, CancellationToken cancellationToken)
    {
        var file = await reader.ReadAsync(request.FilePath, cancellationToken);
        run.FileModifiedAt = file.FileModifiedAt;

        var stale = file.FileModifiedAt is { } modified && clock.GetUtcNow() - modified > TimeSpan.FromMinutes(_options.StaleAfterMinutes);

        var fallback = file.Status == StockFileReadStatus.NotFound || (stale && file.Status is StockFileReadStatus.Success or StockFileReadStatus.InvalidFormat);
        run.Mode = fallback ? SyncMode.Fallback : SyncMode.Normal;

        var failures = new List<SyncFailure>();
        if (!fallback)
        {
            if (file.Status != StockFileReadStatus.Success)
                return Failure(file.ErrorMessage ?? "Не удалось прочитать файл остатков", file.Status == StockFileReadStatus.ReadFailed,
                    file.Status == StockFileReadStatus.InvalidFormat ? FailureReason.InvalidRowFormat : FailureReason.Unknown);

            failures.AddRange(file.Failures.Select(ToSyncFailure));

            foreach (var warning in file.Warnings)
                logger.LogWarning("CSV, строка {Line}: {Details}", warning.LineNumber, warning.Details);

            if (file.Rows.Count == 0)
                return new SyncAttemptResult { Failures = failures };
        }

        var mappings = await _mappings.GetAllAsync(cancellationToken);
        var refresh = mappings.Count == 0 || (!fallback && mappings.Any(mapping => clock.GetUtcNow() - mapping.UpdatedAt >= 
            TimeSpan.FromMinutes(_options.MappingRefreshMinutes)));

        if (refresh)
        {
            var refreshed = await sender.Send(new RefreshMappingCommand(), cancellationToken);
            if (!refreshed.Response.IsSuccess)
                return ApiFailure(refreshed.Response, "Не удалось обновить сопоставления", failures);

            ambiguous.Clear();
            ambiguous.UnionWith(refreshed.AmbiguousBarcodes);
            mappings = await _mappings.GetAllAsync(cancellationToken);
        }

        if (fallback && mappings.Count == 0)
            return Failure("Fallback невозможен: нет сохранённых сопоставлений", true, FailureReason.ProductMappingNotFound);

        var targets = BuildTargets(file, mappings, fallback, ambiguous, failures);
        if (targets.Count == 0)
            return new SyncAttemptResult { Failures = failures };

        var warehouseResult = await warehouses.GetWarehousesAsync(cancellationToken);

        if (!warehouseResult.IsSuccess || warehouseResult.Data is null)
            return ApiFailure(warehouseResult, "Не удалось получить склады", failures);

        var eligible = warehouseResult.Data.Where(warehouse => warehouse.Id > 0 && warehouse.DeliveryType == 1 && !warehouse.IsDeleting)
            .Where(warehouse => _warehouseOptions.WarehouseId is null || warehouse.Id == _warehouseOptions.WarehouseId.Value).ToArray();

        if (eligible.Length != 1 || eligible[0].IsProcessing)
        {
            failures.Add(new SyncFailure
            {
                Reason = FailureReason.WildberriesApiError,
                Details = "Требуется один доступный склад FBS. Проверьте Wb:WarehouseId и состояние склада"
            });
            return new SyncAttemptResult { ShouldRetry = true, Failures = failures };
        }

        var warehouseId = eligible[0].Id;
        var pending = new List<SyncTarget>();

        foreach (var target in targets)
        {
            if (permanent.TryGetValue((warehouseId, target.Balance.ChrtId), out var previous))
            {
                failures.Add(new SyncFailure
                {
                    Barcode = target.Barcode, ChrtId = target.Balance.ChrtId, LineNumber = target.LineNumber,
                    Reason = previous.Reason, Details = previous.Details,
                    HttpStatus = previous.HttpStatus, RequestId = previous.RequestId
                });
            }
            else
                pending.Add(target);
        }

        var results = new ConcurrentBag<SyncAttemptResult>();
        await Parallel.ForEachAsync(pending.Chunk(_options.BatchSize),
            new ParallelOptions
            {
                MaxDegreeOfParallelism = _options.MaxParallelism,
                CancellationToken = cancellationToken
            },
            async (batch, token) =>
            {
                results.Add(await SyncBatchProcessor.SendAsync(stocks, warehouseId, batch, _options.VerifyAfterWrite, token));
            });

        foreach (var result in results)
        {
            failures.AddRange(result.Failures);
            foreach (var failure in result.Failures.Where(f => f.Reason == FailureReason.PermanentProductError))
            {
                if (failure.ChrtId is { } id)
                    permanent.TryAdd((warehouseId, id), failure);
            }
        }

        return new SyncAttemptResult
        {
            ShouldRetry = results.Any(result => result.ShouldRetry),
            RetryAfter = results.Select(result => result.RetryAfter).DefaultIfEmpty(TimeSpan.Zero).Max(),
            UpdatedCount = results.Sum(result => result.UpdatedCount),
            Failures = [.. failures.OrderBy(failure => failure.LineNumber).ThenBy(failure => failure.ChrtId).ThenBy(failure => failure.Reason)]
        };
    }

    /// <summary>
    /// Формирует уникальные товарные позиции для Normal и Fallback с суммированием остатков по chrtId
    /// </summary>
    private static List<SyncTarget> BuildTargets(ParseResult file, IReadOnlyList<ProductMapping> mappings, bool fallback, 
        HashSet<string> ambiguous, List<SyncFailure> failures)
    {
        if (fallback)
        {
            return
            [
                .. mappings.Where(mapping => mapping.ChrtId > 0).GroupBy(mapping => mapping.ChrtId)
                .Select(group => new SyncTarget
                {
                    Barcode = group.First().Barcode,
                    Balance = new StockBalance
                    {
                        ChrtId = group.Key,
                        Amount = 1
                    }
                })
            ];
        }

        var lookup = mappings.ToLookup(mapping => mapping.Barcode, StringComparer.Ordinal);

        var candidates = new List<SyncTarget>();

        foreach (var row in file.Rows)
        {
            var ids = lookup[row.Barcode].Select(mapping => mapping.ChrtId).Where(id => id > 0).Distinct().ToArray();

            if (ambiguous.Contains(row.Barcode) || ids.Length != 1)
            {
                var isAmbiguous = ambiguous.Contains(row.Barcode) || ids.Length > 1;

                failures.Add(new SyncFailure
                {
                    Barcode = row.Barcode,
                    LineNumber = row.LineNumber,
                    Reason = isAmbiguous ? FailureReason.AmbiguousProductMapping : FailureReason.ProductMappingNotFound,
                    Details = isAmbiguous ? "Баркод связан с несколькими размерами" : "Сопоставление баркода не найдено"
                });

                continue;
            }

            candidates.Add(new SyncTarget
            {
                Barcode = row.Barcode,
                LineNumber = row.LineNumber,
                SourceRows = [row],

                Balance = new StockBalance
                {
                    ChrtId = ids[0],
                    Amount = row.Amount
                }
            });
        }

        var targets = new List<SyncTarget>();

        foreach (var group in candidates.GroupBy(target => target.Balance.ChrtId))
        {
            var totalAmount = group.Sum(target => (long)target.Balance.Amount);

            if (totalAmount > MaxStockAmount)
            {
                failures.AddRange(group.Select(target => SyncBatchProcessor.CreateFailure(target, FailureReason.AmountLimitExceeded,
                        $"Суммарный остаток {totalAmount} для " + $"chrtId {group.Key} превышает " + $"допустимое значение {MaxStockAmount}")));
                continue;
            }

            if (group.Count() == 1)
            {
                targets.Add(group.First());
                continue;
            }

            targets.Add(new SyncTarget
            {
                SourceRows = [.. group.SelectMany(target => target.SourceRows)],
                Balance = new StockBalance
                {
                    ChrtId = group.Key,
                    Amount = (int)totalAmount
                }
            });
        }

        return targets;
    }

    /// <summary>
    /// Переносит ошибку парсера в запись истории синхронизации
    /// </summary>
    private static SyncFailure ToSyncFailure(ParseFailure failure) => new()
    {
        Barcode = failure.Barcode, LineNumber = failure.LineNumber,
        Reason = failure.Reason, Details = failure.Details
    };

    /// <summary>
    /// Формирует результат ошибки чтения или локальной подготовки
    /// </summary>
    private static SyncAttemptResult Failure(string details, bool retry, FailureReason reason) => new()
    {
        ShouldRetry = retry,
        Failures = [new SyncFailure { Reason = reason, Details = details }]
    };

    /// <summary>
    /// Формирует результат ошибки API на этапе подготовки, сохраняя предыдущую диагностику
    /// </summary>
    private static SyncAttemptResult ApiFailure(WbResult response, string details, List<SyncFailure> failures)
    {
        failures.Add(new SyncFailure
        {
            Reason = FailureReason.WildberriesApiError,
            Details = details + " " + SyncBatchProcessor.Describe(response),
            HttpStatus = response.HttpStatusCode,
            RequestId = response.Errors.Count > 0 ? response.Errors[0].RequestId : null
        });

        return new SyncAttemptResult
        {
            ShouldRetry = response.FailureKind != WbFailureKind.Configuration,
            RetryAfter = response.RetryAfter ?? TimeSpan.Zero,
            Failures = failures
        };
    }

    /// <summary>
    /// Сохраняет актуальные результаты попытки, заменяя ошибки предыдущей попытки
    /// </summary>
    private async Task SaveAttemptAsync(SyncRun run, SyncAttemptResult result, CancellationToken cancellationToken)
    {
        run.UpdatedCount = result.UpdatedCount;
        run.FailedCount = result.Failures.Count;
        run.LastError = result.Failures.Count > 0 ? result.Failures[0].Details : null;
        await failures.ReplaceForRunAsync(run.Id, result.Failures, cancellationToken);
        await runs.UpdateAsync(run, cancellationToken);
    }

    /// <summary>
    /// Завершает запись истории с отдельным ограниченным токеном даже при отмене прохода
    /// </summary>
    private async Task FinishAsync(SyncRun run)
    {
        run.FinishedAt = clock.GetUtcNow();
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await runs.UpdateAsync(run, cleanup.Token);
    }
}