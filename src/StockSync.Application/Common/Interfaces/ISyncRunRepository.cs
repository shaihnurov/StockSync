using StockSync.Domain.Entities;

namespace StockSync.Application.Common.Interfaces;

/// <summary>
/// Предоставляет методы работы с историей проходов синхронизации товарных остатков
/// </summary>
public interface ISyncRunRepository
{
    /// <summary>
    /// Асинхронно сохраняет новый проход синхронизации и возвращает его идентификатор
    /// </summary>
    Task<long> AddAsync(SyncRun syncRun, CancellationToken cancellationToken);

    /// <summary>
    /// Асинхронно обновляет информацию о проходе синхронизации
    /// </summary>
    Task UpdateAsync(SyncRun syncRun, CancellationToken cancellationToken);

    /// <summary>
    /// Асинхронно получает последний проход синхронизации
    /// </summary>
    Task<SyncRun?> GetLatestAsync(CancellationToken cancellationToken);
}