namespace StockSync.Application.Common.Models.Wildberries;

/// <summary>
/// Информация о складе продавца Wildberries
/// </summary>
public sealed record WarehouseInfo
{
    /// <summary>
    /// Идентификатор склада продавца
    /// </summary>
    public required long Id { get; init; }

    /// <summary>
    /// Название склада продавца
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Тип товаров, принимаемых складом
    /// </summary>
    public int CargoType { get; init; }

    /// <summary>
    /// Тип доставки, поддерживаемый складом
    /// </summary>
    public int DeliveryType { get; init; }

    /// <summary>
    /// Определяет, выполняется ли обновление данных склада
    /// </summary>
    public bool IsProcessing { get; init; }

    /// <summary>
    /// Определяет, находится ли склад в процессе удаления
    /// </summary>
    public bool IsDeleting { get; init; }
}