namespace StockSync.Application.Common.Models.Wildberries;

/// <summary>
/// Тип ошибки взаимодействия с API Wildberries
/// </summary>
public enum WbFailureKind
{
    /// <summary>
    /// Ошибка отсутствует
    /// </summary>
    None = 0,

    /// <summary>
    /// API вернул неуспешный HTTP-ответ
    /// </summary>
    Http = 1,

    /// <summary>
    /// Возникла сетевая ошибка
    /// </summary>
    Network = 2,

    /// <summary>
    /// Превышено время ожидания ответа API
    /// </summary>
    Timeout = 3,

    /// <summary>
    /// API вернул некорректный или неожиданный ответ
    /// </summary>
    InvalidResponse = 4,

    /// <summary>
    /// Обнаружена ошибка конфигурации клиента API
    /// </summary>
    Configuration = 5
}