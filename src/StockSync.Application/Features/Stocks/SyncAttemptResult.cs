using StockSync.Domain.Entities;

namespace StockSync.Application.Features.Stocks;

/// <summary>
/// Итог попытки синхронизации, используемый политикой повторов
/// </summary>
internal sealed class SyncAttemptResult
{
    /// <summary>
    /// Нужно ли повторить весь проход с новым чтением файла
    /// </summary>
    public bool ShouldRetry { get; init; }

    /// <summary>
    /// Минимальная задержка, рекомендованная Wildberries
    /// </summary>
    public TimeSpan RetryAfter { get; init; }

    /// <summary>
    /// Количество успешно отправленных и, при включённой проверке, подтверждённых позиций
    /// </summary>
    public int UpdatedCount { get; init; }

    /// <summary>
    /// Актуальные ошибки попытки
    /// </summary>
    public IReadOnlyList<SyncFailure> Failures { get; init; } = [];

    /// <summary>
    /// Указывает, что попытка завершилась без ошибок
    /// </summary>
    public bool IsSuccess => !ShouldRetry && Failures.Count == 0;
}