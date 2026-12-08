using Microsoft.EntityFrameworkCore;
using StockSync.Application.Common.Interfaces;
using StockSync.Domain.Entities;

namespace StockSync.Persistence.Repositories;

/// <summary>
/// Выполняет операции хранения истории синхронизации
/// </summary>
public sealed class SyncRunRepository(IDbContextFactory<AppDbContext> contextFactory) : ISyncRunRepository
{
    /// <summary>
    /// Фабрика независимых контекстов базы данных
    /// </summary>
    private readonly IDbContextFactory<AppDbContext> _contextFactory = contextFactory;

    /// <summary>
    /// Сохраняет новый проход синхронизации и возвращает его идентификатор
    /// </summary>
    public async Task<long> AddAsync(SyncRun syncRun, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(syncRun);

        if (syncRun.Id != 0)
            throw new ArgumentException("У нового прохода не должно быть сохранённого идентификатора", nameof(syncRun));

        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);

        context.SyncRuns.Add(syncRun);
        await context.SaveChangesAsync(cancellationToken);

        return syncRun.Id;
    }

    /// <summary>
    /// Обновляет данные существующего прохода синхронизации
    /// </summary>
    public async Task UpdateAsync(SyncRun syncRun, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(syncRun);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(syncRun.Id);

        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);

        context.SyncRuns.Update(syncRun);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Возвращает последний проход по времени начала затем по идентификатору
    /// </summary>
    public async Task<SyncRun?> GetLatestAsync(CancellationToken cancellationToken)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.SyncRuns.AsNoTracking().OrderByDescending(run => run.StartedAt)
            .ThenByDescending(run => run.Id).FirstOrDefaultAsync(cancellationToken);
    }
}