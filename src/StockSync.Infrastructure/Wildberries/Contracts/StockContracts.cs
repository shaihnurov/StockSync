using System.Text.Json.Serialization;

namespace StockSync.Infrastructure.Wildberries.Contracts;

/// <summary>
/// Остаток размера товара в запросах и ответах Wildberries
/// </summary>
internal sealed class StockDto
{
    /// <summary>
    /// Идентификатор размера товара
    /// </summary>
    [JsonPropertyName("chrtId")]
    public required ulong ChrtId { get; init; }

    /// <summary>
    /// Количество единиц товара
    /// </summary>
    [JsonPropertyName("amount")]
    public required int Amount { get; init; }
}

/// <summary>
/// Тело запроса обновления остатков
/// </summary>
internal sealed class StockUpdateRequest
{
    /// <summary>
    /// Остатки передаваемых товарных позиций
    /// </summary>
    [JsonPropertyName("stocks")]
    public required StockDto[] Stocks { get; init; }
}

/// <summary>
/// Тело запроса получения остатков
/// </summary>
internal sealed class StockReadRequest
{
    /// <summary>
    /// Идентификаторы запрашиваемых размеров товаров
    /// </summary>
    [JsonPropertyName("chrtIds")]
    public required ulong[] ChrtIds { get; init; }
}

/// <summary>
/// Ответ API с остатками
/// </summary>
internal sealed class StockReadResponse
{
    /// <summary>
    /// Фактические остатки товаров
    /// </summary>
    [JsonPropertyName("stocks")]
    public required StockDto[] Stocks { get; init; }
}