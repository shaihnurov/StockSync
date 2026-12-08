using StockSync.Application.Common.Models.Wildberries;

namespace StockSync.Application.Common.Interfaces;

/// <summary>
/// Предоставляет методы получения информации о складах продавца Wildberries
/// </summary>
public interface IWbWarehousesClient
{
    /// <summary>
    /// Асинхронно получает список складов продавца Wildberries
    /// </summary>
    Task<WbResult<IReadOnlyList<WarehouseInfo>>> GetWarehousesAsync(CancellationToken cancellationToken);
}