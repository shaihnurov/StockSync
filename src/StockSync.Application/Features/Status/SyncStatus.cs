using StockSync.Domain.Entities;

namespace StockSync.Application.Features.Status;

/// <summary>
/// Снимок состояния последнего прохода и его актуальных ошибок
/// </summary>
public sealed class SyncStatus
{
    /// <summary>
    /// Последний проход или null, если синхронизация ещё не выполнялась
    /// </summary>
    public SyncRun? Run { get; init; }

    /// <summary>
    /// Ошибки последнего прохода
    /// </summary>
    public IReadOnlyList<SyncFailure> Failures { get; init; } = [];
}