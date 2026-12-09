using StockSync.Application.Common.Interfaces;
using StockSync.Application.Common.Models.Wildberries;
using StockSync.Domain.Entities;
using StockSync.Domain.Enums;

namespace StockSync.Application.Features.Stocks;

/// <summary>
/// Отправляет один батч, проверяет фактические остатки и классифицирует ошибки API
/// </summary>
internal static class SyncBatchProcessor
{
    /// <summary>
    /// Коды HTTP 409, относящиеся к конкретным товарным позициям
    /// </summary>
    private static readonly HashSet<string> PermanentCodes = new(StringComparer.Ordinal)
    {
        "NotFound", "UploadDataLimit", "DeliveryTypeRestriction", "SubjectRestriction",
        "TnvedRequired", "CargoWarehouseRestrictionMGT", "CargoWarehouseRestrictionSGT",
        "CargoWarehouseRestrictionSGTKGTPlus", "CargoWarehouseRestrictionKGTPlus"
    };

    /// <summary>
    /// Обновляет и при необходимости проверяет остатки одного батча
    /// </summary>
    public static async Task<SyncAttemptResult> SendAsync(IWbStocksClient client, long warehouseId, IReadOnlyList<SyncTarget> targets, 
        bool verify, CancellationToken ct)
    {
        var response = await client.UpdateStocksAsync(warehouseId, [.. targets.Select(target => target.Balance)], ct);

        if (!response.IsSuccess)
            return ClassifyWriteFailure(targets, response);

        if (!verify)
            return new SyncAttemptResult { UpdatedCount = targets.Count };

        var actual = await client.GetStocksAsync(warehouseId, [.. targets.Select(target => target.Balance.ChrtId)], ct);

        if (!actual.IsSuccess || actual.Data is null)
        {
            return new SyncAttemptResult
            {
                ShouldRetry = actual.FailureKind != WbFailureKind.Configuration,
                RetryAfter = actual.RetryAfter ?? TimeSpan.Zero,
                Failures = [.. targets.Select(target => CreateFailure(target, FailureReason.StockVerificationFailed,
                    "Не удалось получить фактические остатки " + Describe(actual), actual))]
            };
        }

        var balances = actual.Data.GroupBy(stock => stock.ChrtId).ToDictionary(group => group.Key, group => group.ToArray());
        var failures = new List<SyncFailure>();

        foreach (var target in targets)
        {
            if (!balances.TryGetValue(target.Balance.ChrtId, out var matches) || matches.Length != 1 || matches[0].Amount != target.Balance.Amount)
            {
                var received = matches is { Length: 1 } ? matches[0].Amount.ToString() : "нет однозначного значения";
                failures.Add(CreateFailure(target, FailureReason.StockVerificationFailed, $"Ожидалось {target.Balance.Amount}, получено: {received}.", actual));
            }
        }

        return new SyncAttemptResult
        {
            UpdatedCount = targets.Count - failures.Count,
            ShouldRetry = failures.Count > 0,
            Failures = failures
        };
    }

    /// <summary>
    /// Исключает только однозначно определённые постоянные ошибки конкретных размеров
    /// </summary>
    private static SyncAttemptResult ClassifyWriteFailure(IReadOnlyList<SyncTarget> targets, WbResult response)
    {
        var permanent = new Dictionary<ulong, WbError>();

        if (response.HttpStatusCode == 409)
        {
            foreach (var error in response.Errors)
            {
                if (error.Code is null || !PermanentCodes.Contains(error.Code))
                {
                    continue;
                }

                foreach (var item in error.Items)
                {
                    // Без точного chrtId нельзя безопасно исключать товар
                    if (item.ChrtId is { } id && id > 0)
                        permanent.TryAdd(id, error);
                }
            }
        }

        var failures = targets.Select(target => permanent.TryGetValue(target.Balance.ChrtId, out var error) 
            ? CreateFailure(target, FailureReason.PermanentProductError, DescribeError(error), response, error) 
            : CreateFailure(target, FailureReason.WildberriesApiError, Describe(response), response)).ToArray();

        return new SyncAttemptResult
        {
            ShouldRetry = response.FailureKind != WbFailureKind.Configuration && failures.Any(failure => failure.Reason != FailureReason.PermanentProductError),
            RetryAfter = response.RetryAfter ?? TimeSpan.Zero,
            Failures = failures
        };
    }

    /// <summary>
    /// Создаёт диагностическую запись, связанную с товаром, исходными строками и ответом API
    /// </summary>
    public static SyncFailure CreateFailure(SyncTarget target, FailureReason reason, string details, WbResult? response = null, WbError? error = null)
    {
        if (target.SourceRows.Count > 1)
        {
            var sources = string.Join("; ", target.SourceRows.Select(row => $"строка {row.LineNumber}, " + $"баркод {row.Barcode}, " + $"остаток {row.Amount}"));
            details += $". Исходные строки CSV: {sources}";
        }

        return new SyncFailure
        {
            Barcode = target.Barcode,
            ChrtId = target.Balance.ChrtId,
            LineNumber = target.LineNumber,
            Reason = reason,
            Details = details,
            HttpStatus = response?.HttpStatusCode,
            RequestId = error?.RequestId ?? (response is not null && response.Errors.Count > 0 ? response.Errors[0].RequestId : null)
        };
    }

    /// <summary>
    /// Возвращает краткое диагностическое описание ответа без заголовков авторизации
    /// </summary>
    public static string Describe(WbResult response) => response.Errors.Count == 0 
        ? $"WB: {response.FailureKind}, HTTP {response.HttpStatusCode?.ToString() ?? "—"}."  : string.Join("; ", response.Errors.Select(DescribeError));

    /// <summary>
    /// Формирует описание отдельной ошибки API
    /// </summary>
    private static string DescribeError(WbError error) =>
        string.IsNullOrEmpty(error.Code) ? error.Message : $"{error.Code}: {error.Message}";
}