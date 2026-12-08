using StockSync.Domain.Enums;

namespace StockSync.Domain.Entities;

/// <summary>
/// Информация о проходе синхронизации товарных остатков
/// </summary>
public sealed class SyncRun
{
    /// <summary>
    /// Уникальный идентификатор прохода синхронизации
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Дата и время начала синхронизации в UTC
    /// </summary>
    public DateTimeOffset StartedAt { get; set; }

    /// <summary>
    /// Дата и время завершения синхронизации в UTC
    /// </summary>
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>
    /// Режим выполнения синхронизации
    /// </summary>
    public SyncMode? Mode { get; set; }

    /// <summary>
    /// Количество выполненных попыток синхронизации
    /// </summary>
    public int Attempts { get; set; }

    /// <summary>
    /// Количество успешно обновлённых товарных позиций
    /// </summary>
    public int UpdatedCount { get; set; }

    /// <summary>
    /// Количество товарных позиций, которые не удалось обновить
    /// </summary>
    public int FailedCount { get; set; }

    /// <summary>
    /// Результат выполнения синхронизации
    /// </summary>
    public bool? Success { get; set; }

    /// <summary>
    /// Описание последней общей ошибки синхронизации
    /// </summary>
    public string? LastError { get; set; }

    /// <summary>
    /// Дата и время последнего изменения файла остатков в UTC
    /// </summary>
    public DateTimeOffset? FileModifiedAt { get; set; }
}