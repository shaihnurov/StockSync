using MediatR;

namespace StockSync.Application.Features.Mapping;

/// <summary>
/// Запрашивает обновление локального снимка сопоставлений товаров Wildberries
/// </summary>
public sealed record RefreshMappingCommand : IRequest<MappingRefreshResult>;