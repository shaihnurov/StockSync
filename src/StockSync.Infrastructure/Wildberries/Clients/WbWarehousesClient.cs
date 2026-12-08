using System.Net;
using Microsoft.Extensions.Options;
using StockSync.Application.Common.Interfaces;
using StockSync.Application.Common.Models.Wildberries;
using StockSync.Infrastructure.Options;
using StockSync.Infrastructure.Wildberries.Contracts;
using StockSync.Infrastructure.Wildberries.Http;

namespace StockSync.Infrastructure.Wildberries.Clients;

/// <summary>
/// Получает информацию о складах продавца Wildberries
/// </summary>
public sealed class WbWarehousesClient(HttpClient client, IOptions<WbOptions> options, TimeProvider timeProvider) : IWbWarehousesClient
{
    /// <summary>
    /// Компонент выполнения HTTP-запросов
    /// </summary>
    private readonly WbHttpTransport _transport = new(client, options.Value.MarketplaceToken, timeProvider);

    /// <summary>
    /// Получает полный список складов продавца
    /// </summary>
    public async Task<WbResult<IReadOnlyList<WarehouseInfo>>> GetWarehousesAsync(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v3/warehouses");

        var response = await _transport.SendAsync<WarehouseDto[]>(request, HttpStatusCode.OK, true, ct);

        if (!response.IsSuccess)
            return WbHttpTransport.ConvertFailure<IReadOnlyList<WarehouseInfo>>(response);

        var warehouses = response.Data;

        if (warehouses is null || warehouses.Any(warehouse => warehouse is null || warehouse.Id <= 0 || warehouse.Name is null || 
            warehouse.DeliveryType <= 0) || warehouses.Select(warehouse => warehouse.Id).Distinct().Count() != warehouses.Length)
        {
            return WbHttpTransport.Failure<IReadOnlyList<WarehouseInfo>>(WbFailureKind.InvalidResponse, "Некорректные данные складов в ответе API",
                response.HttpStatusCode);
        }

        return new WbResult<IReadOnlyList<WarehouseInfo>>
        {
            FailureKind = WbFailureKind.None,
            HttpStatusCode = response.HttpStatusCode,
            Data = [.. warehouses.Select(warehouse => new WarehouseInfo
            {
                Id = warehouse.Id,
                Name = warehouse.Name,
                CargoType = warehouse.CargoType,
                DeliveryType = warehouse.DeliveryType,
                IsProcessing = warehouse.IsProcessing,
                IsDeleting = warehouse.IsDeleting
            })]
        };
    }
}