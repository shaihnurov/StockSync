namespace StockSync.API.Contracts.Status;

/// <summary>
/// Информация об ошибке синхронизации товарной позиции
/// </summary>
public sealed class StatusFailureResponse
{
    /// <summary>
    /// Номер строки в исходном CSV-файле
    /// </summary>
    public int? LineNumber { get; init; }

    /// <summary>
    /// Штрихкод товара
    /// </summary>
    public string? Barcode { get; init; }

    /// <summary>
    /// Строковое представление идентификатора размера товара
    /// </summary>
    public string? ChrtId { get; init; }

    /// <summary>
    /// Причина возникновения ошибки
    /// </summary>
    public required string Reason { get; init; }

    /// <summary>
    /// Подробное описание ошибки
    /// </summary>
    public required string Details { get; init; }

    /// <summary>
    /// HTTP-код ответа Wildberries
    /// </summary>
    public int? HttpStatus { get; init; }

    /// <summary>
    /// Идентификатор запроса Wildberries
    /// </summary>
    public string? RequestId { get; init; }
}