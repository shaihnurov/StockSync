using StockSync.Domain.Enums;

namespace StockSync.Domain.Entities;

/// <summary>
/// Информация об ошибке, возникшей при синхронизации товарной позиции
/// </summary>
public sealed class SyncFailure
{
    /// <summary>
    /// Уникальный идентификатор ошибки
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Идентификатор прохода синхронизации
    /// </summary>
    public long SyncRunId { get; set; }

    /// <summary>
    /// Номер строки в исходном CSV-файле
    /// </summary>
    public int? LineNumber { get; set; }

    /// <summary>
    /// Штрихкод товарной позиции
    /// </summary>
    public string? Barcode { get; set; }

    /// <summary>
    /// Идентификатор размера товара Wildberries
    /// </summary>
    public ulong? ChrtId { get; set; }

    /// <summary>
    /// Причина возникновения ошибки
    /// </summary>
    public FailureReason Reason { get; set; }

    /// <summary>
    /// Подробное описание ошибки
    /// </summary>
    public string Details { get; set; } = string.Empty;

    /// <summary>
    /// HTTP-код ответа API Wildberries
    /// </summary>
    public int? HttpStatus { get; set; }

    /// <summary>
    /// Идентификатор запроса API Wildberries
    /// </summary>
    public string? RequestId { get; set; }
}