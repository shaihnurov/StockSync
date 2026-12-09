namespace StockSync.Infrastructure.Hosting;

/// <summary>
/// Коды завершения процесса в режиме однократной синхронизации
/// </summary>
public enum SyncExitCode
{
    /// <summary>
    /// Все позиции успешно обработаны в рамках прохода
    /// </summary>
    Success = 0,

    /// <summary>
    /// Синхронизация завершилась с ошибками или не удалось запустить приложение
    /// </summary>
    Failed = 1,

    /// <summary>
    /// Выполнение было отменено до завершения прохода
    /// </summary>
    Cancelled = 130
}