namespace StockSync.Application.Common.Models.Wildberries;

/// <summary>
/// Информация об остатке товарной позиции Wildberries
/// </summary>
public sealed record StockBalance
{
    /// <summary>
    /// Идентификатор размера товара Wildberries
    /// </summary>
    public required ulong ChrtId { get; init; }

    /// <summary>
    /// Количество единиц товара на складе
    /// </summary>
    public required int Amount { get; init; }
}