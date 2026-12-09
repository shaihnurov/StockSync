namespace StockSync.API.Contracts.Status;

/// <summary>
/// Состояние последнего прохода синхронизации
/// </summary>
public sealed class StatusResponse
{
    /// <summary>
    /// Идентификатор последнего прохода
    /// </summary>
    public long? RunId { get; init; }

    /// <summary>
    /// Дата и время начала синхронизации
    /// </summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>
    /// Дата и время завершения синхронизации
    /// </summary>
    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>
    /// Режим выполнения синхронизации
    /// </summary>
    public string? Mode { get; init; }

    /// <summary>
    /// Количество выполненных попыток
    /// </summary>
    public int Attempts { get; init; }

    /// <summary>
    /// Количество успешно обновлённых товаров
    /// </summary>
    public int UpdatedCount { get; init; }

    /// <summary>
    /// Количество товарных позиций с ошибками
    /// </summary>
    public int FailedCount { get; init; }

    /// <summary>
    /// Результат выполнения последнего прохода
    /// </summary>
    public bool? Success { get; init; }

    /// <summary>
    /// Описание последней общей ошибки
    /// </summary>
    public string? LastError { get; init; }

    /// <summary>
    /// Дата последнего изменения прочитанного CSV-файла
    /// </summary>
    public DateTimeOffset? FileModifiedAt { get; init; }

    /// <summary>
    /// Определяет, устарел ли файл товарных остатков
    /// </summary>
    public bool? IsFileStale { get; init; }

    /// <summary>
    /// Допустимый возраст файла остатков в минутах
    /// </summary>
    public int StaleAfterMinutes { get; init; }

    /// <summary>
    /// Коллекция ошибок последнего прохода
    /// </summary>
    public IReadOnlyList<StatusFailureResponse> Failures { get; init; } = [];
}