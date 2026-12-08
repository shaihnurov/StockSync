using StockSync.Domain.Enums;

namespace StockSync.Domain.Models;

/// <summary>
/// Результат чтения и разбора файла товарных остатков
/// </summary>
public sealed class ParseResult
{
    /// <summary>
    /// Состояние результата чтения файла
    /// </summary>
    public required StockFileReadStatus Status { get; init; }

    /// <summary>
    /// Коллекция успешно обработанных товарных позиций
    /// </summary>
    public IReadOnlyList<StockRow> Rows { get; init; } = [];

    /// <summary>
    /// Коллекция ошибок разбора товарных позиций
    /// </summary>
    public IReadOnlyList<ParseFailure> Failures { get; init; } = [];

    /// <summary>
    /// Коллекция предупреждений, возникших при разборе файла
    /// </summary>
    public IReadOnlyList<ParseFailure> Warnings { get; init; } = [];

    /// <summary>
    /// Дата и время последнего изменения файла в UTC
    /// </summary>
    public DateTimeOffset? FileModifiedAt { get; init; }

    /// <summary>
    /// Описание общей ошибки чтения файла
    /// </summary>
    public string? ErrorMessage { get; init; }

    /// <summary>
    /// Определяет, был ли файл успешно прочитан
    /// </summary>
    public bool IsSuccess => Status == StockFileReadStatus.Success;
}