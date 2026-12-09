using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using StockSync.Application.Common.Interfaces;
using StockSync.Application.Common.Models.Wildberries;
using StockSync.Infrastructure.Options;
using StockSync.Infrastructure.Wildberries.Contracts;
using StockSync.Infrastructure.Wildberries.Http;

namespace StockSync.Infrastructure.Wildberries.Clients;

/// <summary>
/// Выполняет операции обновления и получения остатков товаров Wildberries
/// </summary>
public sealed class WbStocksClient(HttpClient client, IOptions<WbOptions> options, TimeProvider timeProvider) : IWbStocksClient
{
    /// <summary>
    /// Максимальное число товарных позиций в одном запросе
    /// </summary>
    private const int MaxBatchSize = 1000;

    /// <summary>
    /// Максимальный допустимый отправляемый остаток
    /// </summary>
    private const int MaxAmount = 100000;

    /// <summary>
    /// Компонент выполнения HTTP-запросов
    /// </summary>
    private readonly WbHttpTransport _transport = new(client, options.Value.MarketplaceToken, timeProvider);

    /// <summary>
    /// Обновляет остатки одного батча на указанном складе
    /// </summary>
    public async Task<WbResult> UpdateStocksAsync(long warehouseId, IReadOnlyCollection<StockBalance> stocks, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(stocks);
        ct.ThrowIfCancellationRequested();

        if (warehouseId <= 0 || stocks.Count is < 1 or > MaxBatchSize || stocks.Any(stock => stock.ChrtId == 0 || stock.Amount is < 0 or > MaxAmount) ||
            stocks.Select(stock => stock.ChrtId).Distinct().Count() != stocks.Count)
        {
            return WbHttpTransport.Failure<object>(WbFailureKind.Configuration, "Некорректный склад или батч остатков");
        }

        using var request = new HttpRequestMessage(HttpMethod.Put, GetPath(warehouseId))
        {
            Content = JsonContent.Create(new StockUpdateRequest
            {
                Stocks = [.. stocks.Select(stock => new StockDto
                {
                    ChrtId = stock.ChrtId,
                    Amount = stock.Amount
                })]
            })
        };

        return await _transport.SendAsync<object>(request, HttpStatusCode.NoContent, false, ct);
    }

    /// <summary>
    /// Получает фактические остатки указанных размеров на складе, объединяя идентичные записи одного chrtId
    /// </summary>
    public async Task<WbResult<IReadOnlyList<StockBalance>>> GetStocksAsync(long warehouseId, IReadOnlyCollection<ulong> chrtIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(chrtIds);
        ct.ThrowIfCancellationRequested();

        if (warehouseId <= 0 || chrtIds.Count is < 1 or > MaxBatchSize || chrtIds.Any(id => id == 0))
        {
            return WbHttpTransport.Failure<IReadOnlyList<StockBalance>>(WbFailureKind.Configuration, "Некорректный склад или список идентификаторов");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, GetPath(warehouseId))
        {
            Content = JsonContent.Create(new StockReadRequest
            {
                ChrtIds = [.. chrtIds]
            })
        };

        var response = await _transport.SendAsync<StockReadResponse>(request, HttpStatusCode.OK, true, ct);

        if (!response.IsSuccess)
            return WbHttpTransport.ConvertFailure<IReadOnlyList<StockBalance>>(response);

        var requestedIds = chrtIds.ToHashSet();
        var stocks = response.Data?.Stocks;

        if (stocks is null || stocks.Any(stock => stock is null || !requestedIds.Contains(stock.ChrtId) || stock.Amount < 0))
            return WbHttpTransport.Failure<IReadOnlyList<StockBalance>>(WbFailureKind.InvalidResponse, "Некорректные данные остатков в ответе API", response.HttpStatusCode);

        var balances = new List<StockBalance>();

        foreach (var group in stocks.GroupBy(stock => stock.ChrtId))
        {
            ct.ThrowIfCancellationRequested();

            var amounts = group.Select(stock => stock.Amount).Distinct().ToArray();

            if (amounts.Length != 1)
            {
                return WbHttpTransport.Failure<IReadOnlyList<StockBalance>>(WbFailureKind.InvalidResponse, 
                    $"API вернул разные остатки для chrtId " + $"{group.Key}: {string.Join(", ", amounts)}", response.HttpStatusCode);
            }

            balances.Add(new StockBalance
            {
                ChrtId = group.Key,
                Amount = amounts[0]
            });
        }

        return new WbResult<IReadOnlyList<StockBalance>>
        {
            FailureKind = WbFailureKind.None,
            HttpStatusCode = response.HttpStatusCode,
            Data = balances
        };
    }

    /// <summary>
    /// Формирует относительный путь к API остатков указанного склада
    /// </summary>
    private static string GetPath(long warehouseId) => "/api/v3/stocks/" + warehouseId.ToString(CultureInfo.InvariantCulture);
}