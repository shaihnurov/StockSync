namespace StockSync.Infrastructure.Hosting;

/// <summary>
/// Определяет режим работы фонового сервиса при запуске процесса
/// </summary>
public sealed class SyncLaunchOptions
{
    /// <summary>
    /// Указывает, что требуется выполнить один проход и остановить приложение
    /// </summary>
    public bool RunOnce { get; init; }
}