using MediatR;
using StockSync.Application.Common.Interfaces;

namespace StockSync.Application.Features.Status;

/// <summary>
/// Читает состояние синхронизации из репозиториев без обращений к Wildberries
/// </summary>
public sealed class GetStatusQueryHandler(ISyncRunRepository runs, ISyncFailureRepository failures) : IRequestHandler<GetStatusQuery, SyncStatus>
{
    /// <summary>
    /// Репозиторий проходов
    /// </summary>
    private readonly ISyncRunRepository _runs = runs;

    /// <summary>
    /// Репозиторий ошибок
    /// </summary>
    private readonly ISyncFailureRepository _failures = failures;

    /// <summary>
    /// Возвращает последний проход и связанные с ним ошибки
    /// </summary>
    public async Task<SyncStatus> Handle(GetStatusQuery request, CancellationToken cancellationToken)
    {
        var run = await _runs.GetLatestAsync(cancellationToken);
        return new SyncStatus
        {
            Run = run,
            Failures = run is null ? [] : await _failures.GetByRunIdAsync(run.Id, cancellationToken)
        };
    }
}