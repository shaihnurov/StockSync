namespace StockSync.Application.Common.Options;

/// <summary>
/// Настройки выбора склада, доступные слою Application независимо от HTTP-клиентов
/// </summary>
public sealed class WarehouseSelectionOptions
{
    /// <summary>
    /// Секция конфигурации Wildberries
    /// </summary>
    public const string SectionName = "Wb";

    /// <summary>
    /// Идентификатор явно выбранного склада; null означает автоматический выбор
    /// </summary>
    public long? WarehouseId { get; set; }
}