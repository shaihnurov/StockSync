using System.Text.Json.Serialization;

namespace StockSync.Infrastructure.Wildberries.Contracts;

/// <summary>
/// Данные склада продавца из ответа API
/// </summary>
internal sealed class WarehouseDto
{
    /// <summary>
    /// Идентификатор склада
    /// </summary>
    [JsonPropertyName("id")]
    public required long Id { get; init; }

    /// <summary>
    /// Название склада
    /// </summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>
    /// Тип принимаемого товара
    /// </summary>
    [JsonPropertyName("cargoType")]
    public int CargoType { get; init; }

    /// <summary>
    /// Тип доставки
    /// </summary>
    [JsonPropertyName("deliveryType")]
    public required int DeliveryType { get; init; }

    /// <summary>
    /// Признак обновления склада
    /// </summary>
    [JsonPropertyName("isProcessing")]
    public required bool IsProcessing { get; init; }

    /// <summary>
    /// Признак удаления склада
    /// </summary>
    [JsonPropertyName("isDeleting")]
    public required bool IsDeleting { get; init; }
}