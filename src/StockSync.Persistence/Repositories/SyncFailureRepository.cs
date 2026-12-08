using Microsoft.EntityFrameworkCore;
using StockSync.Application.Common.Interfaces;
using StockSync.Domain.Entities;

namespace StockSync.Persistence.Repositories;

/// <summary>
/// Выполняет операции хранения ошибок проходов синхронизации
/// </summary>
public sealed class SyncFailureRepository(IDbContextFactory<AppDbContext> contextFactory) : ISyncFailureRepository
{
    /// <summary>
    /// Фабрика независимых контекстов базы данных
    /// </summary>
    private readonly IDbContextFactory<AppDbContext> _contextFactory = contextFactory;

    /// <summary>
    /// Получает сохранённые ошибки указанного прохода без трекинга
    /// </summary>
    public async Task<IReadOnlyList<SyncFailure>> GetByRunIdAsync(long syncRunId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(syncRunId);
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        return await context.SyncFailures.AsNoTracking().Where(failure => failure.SyncRunId == syncRunId).OrderBy(failure => failure.Id).ToListAsync(ct);
    }

    /// <summary>
    /// Атомарно заменяет ошибки указанного прохода актуальным набором
    /// </summary>
    public async Task ReplaceForRunAsync(long syncRunId, IReadOnlyCollection<SyncFailure> failures, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(syncRunId);
        ArgumentNullException.ThrowIfNull(failures);

        if (failures.Any(failure => failure.SyncRunId != 0 && failure.SyncRunId != syncRunId))
            throw new ArgumentException("Переданы ошибки другого прохода синхронизации", nameof(failures));

        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var exists = await context.SyncRuns.AnyAsync(run => run.Id == syncRunId, ct);

        if (!exists)
            throw new InvalidOperationException("Проход синхронизации не найден");

        await context.SyncFailures.Where(failure => failure.SyncRunId == syncRunId).ExecuteDeleteAsync(ct);

        if (failures.Count > 0)
        {
            context.SyncFailures.AddRange(failures.Select(failure => new SyncFailure
            {
                SyncRunId = syncRunId,
                Barcode = failure.Barcode,
                ChrtId = failure.ChrtId,
                LineNumber = failure.LineNumber,
                Reason = failure.Reason,
                Details = failure.Details,
                HttpStatus = failure.HttpStatus,
                RequestId = failure.RequestId
            }));

            await context.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }
}