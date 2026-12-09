using StockSync.Application.Common.Models.Wildberries;
using StockSync.Domain.Models;

namespace StockSync.Application.Features.Stocks;

/// <summary>
/// Подготовленная к отправке позиция с информацией
/// об исходных данных
/// </summary>
internal sealed class SyncTarget
{
    /// <summary>
    /// Идентификатор размера и отправляемый остаток
    /// </summary>
    public required StockBalance Balance { get; init; }

    /// <summary>
    /// Исходный баркод для диагностики отдельной строки
    /// </summary>
    public string? Barcode { get; init; }

    /// <summary>
    /// Номер строки CSV для неагрегированной позиции
    /// </summary>
    public int? LineNumber { get; init; }

    /// <summary>
    /// Исходные строки CSV, использованные
    /// при формировании товарного остатка
    /// </summary>
    public IReadOnlyList<StockRow> SourceRows { get; init; } = [];
}