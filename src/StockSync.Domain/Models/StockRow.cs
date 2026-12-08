namespace StockSync.Domain.Models;

/// <summary>
/// Товарная позиция, полученная из файла остатков
/// </summary>
public sealed record StockRow
{
    /// <summary>
    /// Номер строки в CSV-файле
    /// </summary>
    public int LineNumber { get; init; }

    /// <summary>
    /// Штрихкод товара
    /// </summary>
    public required string Barcode { get; init; }

    /// <summary>
    /// Исходное количество товара на складе
    /// </summary>
    public int Amount { get; init; }
}