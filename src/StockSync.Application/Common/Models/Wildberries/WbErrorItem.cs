namespace StockSync.Application.Common.Models.Wildberries;

/// <summary>
/// Информация о товарной позиции, при обработке которой возникла ошибка API Wildberries
/// </summary>
public sealed record WbErrorItem
{
    /// <summary>
    /// Идентификатор размера товара Wildberries
    /// </summary>
    public ulong? ChrtId { get; init; }

    /// <summary>
    /// Количество товара, переданное при обновлении остатка
    /// </summary>
    public int? Amount { get; init; }

    /// <summary>
    /// Штрихкод товарной позиции
    /// </summary>
    public string? Barcode { get; init; }
}