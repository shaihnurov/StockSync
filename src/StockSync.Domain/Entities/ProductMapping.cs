namespace StockSync.Domain.Entities;

/// <summary>
/// Сопоставление штрихкода товара с идентификатором размера товара Wildberries
/// </summary>
public sealed class ProductMapping
{
    /// <summary>
    /// Штрихкод товара
    /// </summary>
    public required string Barcode { get; set; }

    /// <summary>
    /// Идентификатор размера товара Wildberries
    /// </summary>
    public ulong ChrtId { get; set; }

    /// <summary>
    /// Дата и время обновления сопоставления в UTC
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }
}