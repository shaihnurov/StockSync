using StockSync.Application.Common.Models.Wildberries;

namespace StockSync.Application.Common.Interfaces;

/// <summary>
/// Предоставляет методы получения и обновления товарных остатков Wildberries
/// </summary>
public interface IWbStocksClient
{
    /// <summary>
    /// Асинхронно обновляет остатки товаров на указанном складе
    /// </summary>
    Task<WbResult> UpdateStocksAsync(long warehouseId, IReadOnlyCollection<StockBalance> stocks, CancellationToken cancellationToken);

    /// <summary>
    /// Асинхронно получает остатки указанных товаров на складе
    /// </summary>
    Task<WbResult<IReadOnlyList<StockBalance>>> GetStocksAsync(long warehouseId, IReadOnlyCollection<ulong> chrtIds, CancellationToken cancellationToken);
}