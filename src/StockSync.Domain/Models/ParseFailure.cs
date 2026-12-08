using StockSync.Domain.Enums;

namespace StockSync.Domain.Models;

/// <summary>
/// Информация об ошибке или предупреждении, возникшем при разборе файла остатков
/// </summary>
public sealed record ParseFailure
{
    /// <summary>
    /// Номер строки в CSV-файле
    /// </summary>
    public int LineNumber { get; init; }

    /// <summary>
    /// Исходный штрихкод товара
    /// </summary>
    public string? Barcode { get; init; }

    /// <summary>
    /// Причина возникновения ошибки или предупреждения
    /// </summary>
    public FailureReason Reason { get; init; }

    /// <summary>
    /// Подробное описание ошибки или предупреждения
    /// </summary>
    public string Details { get; init; } = string.Empty;
}