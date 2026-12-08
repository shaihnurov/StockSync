using StockSync.Domain.Entities;

namespace StockSync.Application.Common.Interfaces;

/// <summary>
/// Предоставляет методы работы с ошибками, возникшими при синхронизации товарных остатков
/// </summary>
public interface ISyncFailureRepository
{
    /// <summary>
    /// Асинхронно получает ошибки указанного прохода синхронизации
    /// </summary>
    Task<IReadOnlyList<SyncFailure>> GetByRunIdAsync(long syncRunId, CancellationToken cancellationToken);

    /// <summary>
    /// Асинхронно заменяет ошибки указанного прохода синхронизации актуальным набором ошибок в рамках одной транзакции
    /// </summary>
    Task ReplaceForRunAsync(long syncRunId, IReadOnlyCollection<SyncFailure> failures, CancellationToken cancellationToken);
}