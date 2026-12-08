using StockSync.Application.Common.Models.Wildberries;

namespace StockSync.Application.Features.Stocks;

/// <summary>
/// Подготовленная к отправке позиция с информацией об исходных данных
/// </summary>
internal sealed class SyncTarget
{
    /// <summary>
    /// Идентификатор размера и отправляемый остаток
    /// </summary>
    public required StockBalance Balance { get; init; }

    /// <summary>
    /// Исходный баркод для диагностики
    /// </summary>
    public string? Barcode { get; init; }

    /// <summary>
    /// Номер строки CSV, если позиция получена из файла
    /// </summary>
    public int? LineNumber { get; init; }
}