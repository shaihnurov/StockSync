using StockSync.Application.Common.Models.Wildberries;

namespace StockSync.Application.Common.Interfaces;

/// <summary>
/// Предоставляет методы получения информации о карточках товаров Wildberries
/// </summary>
public interface IWbContentClient
{
    /// <summary>
    /// Асинхронно получает полный список сопоставлений размеров товаров с их штрихкодами
    /// </summary>
    Task<WbResult<IReadOnlyList<ProductSizeMapping>>> GetProductMappingsAsync(CancellationToken cancellationToken);
}