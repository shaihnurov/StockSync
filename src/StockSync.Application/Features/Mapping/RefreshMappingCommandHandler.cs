using MediatR;
using Microsoft.Extensions.Logging;
using StockSync.Application.Common.Interfaces;
using StockSync.Application.Common.Models.Wildberries;
using StockSync.Domain.Entities;

namespace StockSync.Application.Features.Mapping;

/// <summary>
/// Обновляет кэш сопоставлений только после получения полного корректного каталога
/// </summary>
public sealed class RefreshMappingCommandHandler(IWbContentClient content, IProductMappingRepository repository,
    TimeProvider clock, ILogger<RefreshMappingCommandHandler> logger) : IRequestHandler<RefreshMappingCommand, MappingRefreshResult>
{
    /// <summary>
    /// Клиент каталога Wildberries
    /// </summary>
    private readonly IWbContentClient _content = content;

    /// <summary>
    /// Репозиторий локального снимка
    /// </summary>
    private readonly IProductMappingRepository _repository = repository;

    /// <summary>
    /// Источник текущего времени
    /// </summary>
    private readonly TimeProvider _clock = clock;

    /// <summary>
    /// Журнал обновления сопоставлений
    /// </summary>
    private readonly ILogger<RefreshMappingCommandHandler> _logger = logger;

    /// <summary>
    /// Загружает каталог, исключает неоднозначные баркоды и атомарно заменяет снимок
    /// </summary>
    public async Task<MappingRefreshResult> Handle(RefreshMappingCommand request, CancellationToken ct)
    {
        var response = await _content.GetProductMappingsAsync(ct);

        if (!response.IsSuccess)
            return new MappingRefreshResult { Response = response };

        if (response.Data is null)
        {
            return new MappingRefreshResult
            {
                Response = new WbResult
                {
                    FailureKind = WbFailureKind.InvalidResponse,
                    Errors = [new WbError { Message = "Отсутствуют данные каталога" }]
                }
            };
        }

        var groups = response.Data.Where(size => size.ChrtId > 0).SelectMany(size => size.Barcodes.Where(barcode => !string.IsNullOrWhiteSpace(barcode))
                .Select(barcode => (Barcode: barcode.Trim(), size.ChrtId))).GroupBy(item => item.Barcode, StringComparer.Ordinal);

        var snapshot = new List<ProductMapping>();
        var ambiguous = new List<string>();
        var now = _clock.GetUtcNow();

        foreach (var group in groups)
        {
            ct.ThrowIfCancellationRequested();
            var ids = group.Select(item => item.ChrtId).Distinct().ToArray();
            if (ids.Length != 1)
            {
                ambiguous.Add(group.Key);
                _logger.LogWarning("Неоднозначный баркод {Barcode} исключён из кэша", group.Key);
                continue;
            }

            snapshot.Add(new ProductMapping { Barcode = group.Key, ChrtId = ids[0], UpdatedAt = now });
        }

        await _repository.ReplaceAllAsync(snapshot, ct);
        _logger.LogInformation("Сохранено сопоставлений: {Count}; неоднозначных баркодов: {Ambiguous}", snapshot.Count, ambiguous.Count);

        return new MappingRefreshResult
        {
            Response = response,
            MappingCount = snapshot.Count,
            AmbiguousBarcodes = ambiguous
        };
    }
}