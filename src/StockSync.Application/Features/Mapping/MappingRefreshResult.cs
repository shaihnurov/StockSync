using StockSync.Application.Common.Models.Wildberries;

namespace StockSync.Application.Features.Mapping;

/// <summary>
/// Результат получения и сохранения сопоставлений товаров
/// </summary>
public sealed class MappingRefreshResult
{
    /// <summary>
    /// Результат запроса полного каталога
    /// </summary>
    public required WbResult Response { get; init; }

    /// <summary>
    /// Количество сохранённых уникальных баркодов
    /// </summary>
    public int MappingCount { get; init; }

    /// <summary>
    /// Баркоды, связанные с несколькими разными размерами и исключённые из кэша
    /// </summary>
    public IReadOnlyList<string> AmbiguousBarcodes { get; init; } = [];
}