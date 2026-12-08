using MediatR;

namespace StockSync.Application.Features.Status;

/// <summary>
/// Запрашивает состояние последнего прохода синхронизации
/// </summary>
public sealed record GetStatusQuery : IRequest<SyncStatus>;