namespace StockSync.Application.Common.Models.Wildberries;

/// <summary>
/// Информация о сопоставлении размера товара Wildberries с его штрихкодами
/// </summary>
public sealed record ProductSizeMapping
{
    /// <summary>
    /// Идентификатор размера товара Wildberries
    /// </summary>
    public required ulong ChrtId { get; init; }

    /// <summary>
    /// Коллекция штрихкодов размера товара
    /// </summary>
    public IReadOnlyList<string> Barcodes { get; init; } = [];
}