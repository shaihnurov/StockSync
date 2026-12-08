namespace StockSync.Application.Common.Options;

/// <summary>
/// Настройки процесса синхронизации товарных остатков
/// </summary>
public sealed class SyncOptions
{
    /// <summary>
    /// Название секции конфигурации синхронизации
    /// </summary>
    public const string SectionName = "Sync";

    /// <summary>
    /// Путь к CSV-файлу с товарными остатками
    /// </summary>
    public string FilePath { get; set; } = string.Empty;

    /// <summary>
    /// Интервал между проходами синхронизации в секундах
    /// </summary>
    public int IntervalSeconds { get; set; } = 60;

    /// <summary>
    /// Максимальный возраст файла остатков в минутах
    /// </summary>
    public int StaleAfterMinutes { get; set; } = 60;

    /// <summary>
    /// Максимальное количество товарных позиций в одном запросе
    /// </summary>
    public int BatchSize { get; set; } = 1000;

    /// <summary>
    /// Максимальное количество параллельно выполняемых операций отправки остатков
    /// </summary>
    public int MaxParallelism { get; set; } = 2;

    /// <summary>
    /// Максимальная задержка между повторными попытками синхронизации в секундах
    /// </summary>
    public int RetryMaxDelaySeconds { get; set; } = 30;

    /// <summary>
    /// Определяет необходимость проверки остатков после их обновления
    /// </summary>
    public bool VerifyAfterWrite { get; set; } = true;

    /// <summary>
    /// Интервал обновления сопоставлений штрихкодов с идентификаторами размеров товаров в минутах
    /// </summary>
    public int MappingRefreshMinutes { get; set; } = 60;

    /// <summary>
    /// Максимальное количество попыток синхронизации в режиме однократного запуска
    /// </summary>
    public int OnceMaxAttempts { get; set; } = 3;

    /// <summary>
    /// Максимальная продолжительность синхронизации в режиме однократного запуска в секундах
    /// </summary>
    public int OnceTimeoutSeconds { get; set; } = 180;
}