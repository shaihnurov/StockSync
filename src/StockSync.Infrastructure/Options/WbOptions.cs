namespace StockSync.Infrastructure.Options;

/// <summary>
/// Настройки взаимодействия с API Wildberries
/// </summary>
public sealed class WbOptions
{
    /// <summary>
    /// Название секции конфигурации Wildberries
    /// </summary>
    public const string SectionName = "Wb";

    /// <summary>
    /// Базовый адрес API для работы с контентом и карточками товаров
    /// </summary>
    public string ContentBaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Базовый адрес API для работы с маркетплейсом
    /// </summary>
    public string MarketplaceBaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Базовый адрес API общих методов Wildberries
    /// </summary>
    public string CommonBaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Токен авторизации для доступа к API маркетплейса
    /// </summary>
    public string MarketplaceToken { get; set; } = string.Empty;

    /// <summary>
    /// Токен авторизации для доступа к API контента
    /// </summary>
    public string ContentToken { get; set; } = string.Empty;

    /// <summary>
    /// Идентификатор склада продавца для синхронизации остатков
    /// </summary>
    public long? WarehouseId { get; set; }

    /// <summary>
    /// Максимальное количество запросов к API в секунду
    /// </summary>
    public int MaxRequestsPerSecond { get; set; } = 1;

    /// <summary>
    /// Определяет необходимость использования системного прокси при выполнении HTTP-запросов
    /// </summary>
    public bool UseProxy { get; set; } = false;

    /// <summary>
    /// Минимальный интервал между HTTP запросами к Wildberries в миллисекундах
    /// </summary>
    public int MinRequestIntervalMilliseconds { get; set; } = 1500;

    /// <summary>
    /// Возвращает токен контента или токен маркетплейса, если отдельный токен контента не задан
    /// </summary>
    public string EffectiveContentToken => string.IsNullOrWhiteSpace(ContentToken) ? MarketplaceToken : ContentToken;
}