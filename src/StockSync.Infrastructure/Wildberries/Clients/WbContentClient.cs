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
/// Получает карточки товаров и извлекает сопоставления размеров со штрихкодами
/// </summary>
public sealed class WbContentClient(HttpClient client, IOptions<WbOptions> options, TimeProvider timeProvider) : IWbContentClient
{
    /// <summary>
    /// Максимальное количество карточек на странице
    /// </summary>
    private const int PageSize = 100;

    /// <summary>
    /// Компонент выполнения HTTP-запросов
    /// </summary>
    private readonly WbHttpTransport _transport = new(client, options.Value.EffectiveContentToken, timeProvider);

    /// <summary>
    /// Получает полный набор сопоставлений размеров товаров с их штрихкодами
    /// </summary>
    public async Task<WbResult<IReadOnlyList<ProductSizeMapping>>> GetProductMappingsAsync(CancellationToken ct)
    {
        var mappings = new List<ProductSizeMapping>();
        var seenCursors = new HashSet<(string UpdatedAt, long NmId)>();
        string? updatedAt = null;
        long? nmId = null;

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            using var request = new HttpRequestMessage(HttpMethod.Post, "/content/v2/get/cards/list")
            {
                Content = JsonContent.Create(new CardsListRequest
                {
                    Settings = new CardsSettingsDto
                    {
                        Sort = new CardsSortDto 
                        { 
                            Ascending = true 
                        },
                        Filter = new CardsFilterDto 
                        { 
                            WithPhoto = -1 
                        },
                        Cursor = new CardsCursorRequestDto
                        {
                            Limit = PageSize,
                            UpdatedAt = updatedAt,
                            NmId = nmId
                        }
                    }
                })
            };

            var response = await _transport.SendAsync<CardsListResponse>(request, HttpStatusCode.OK, true, ct);

            if (!response.IsSuccess)
                return WbHttpTransport.ConvertFailure<IReadOnlyList<ProductSizeMapping>>(response);
            
            var page = response.Data;

            if (page?.Cards is null || page.Cursor is null || page.Cursor.Total is < 0 or > PageSize || page.Cursor.Total != page.Cards.Length ||
                page.Cards.Any(card => card is null || card.Sizes is null || card.Sizes.Any(size => size is null || size.ChrtId == 0 || 
                size.Skus is null || size.Skus.Any(barcode => barcode is null))))
            {
                return WbHttpTransport.Failure<IReadOnlyList<ProductSizeMapping>>(WbFailureKind.InvalidResponse, "Некорректная страница карточек Wildberries",
                    response.HttpStatusCode);
            }

            foreach (var size in page.Cards.SelectMany(card => card.Sizes))
            {
                mappings.Add(new ProductSizeMapping
                {
                    ChrtId = size.ChrtId,
                    Barcodes = size.Skus
                });
            }

            if (page.Cursor.Total < PageSize)
            {
                return new WbResult<IReadOnlyList<ProductSizeMapping>>
                {
                    FailureKind = WbFailureKind.None,
                    HttpStatusCode = response.HttpStatusCode,
                    Data = mappings
                };
            }

            if (string.IsNullOrWhiteSpace(page.Cursor.UpdatedAt) || page.Cursor.NmId is null or <= 0 ||
                !seenCursors.Add((page.Cursor.UpdatedAt, page.Cursor.NmId.Value)))
            {
                return WbHttpTransport.Failure<IReadOnlyList<ProductSizeMapping>>(WbFailureKind.InvalidResponse,
                    "Отсутствует или повторяется курсор пагинации карточек", response.HttpStatusCode);
            }

            updatedAt = page.Cursor.UpdatedAt;
            nmId = page.Cursor.NmId;
        }
    }
}