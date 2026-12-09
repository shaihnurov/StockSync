namespace StockSync.API.Startup;

/// <summary>
/// Отделяет специальный аргумент однократного запуска от параметров конфигурации
/// </summary>
public sealed class SyncLaunchArguments
{
    /// <summary>
    /// Определяет необходимость выполнить только один логический проход синхронизации
    /// </summary>
    public bool RunOnce { get; private init; }

    /// <summary>
    /// Аргументы, передаваемые стандартному провайдеру конфигурации
    /// </summary>
    public string[] ConfigurationArguments { get; private init; } = [];

    /// <summary>
    /// Извлекает флаг --once, сохраняя остальные аргументы в исходном порядке
    /// </summary>
    public static SyncLaunchArguments Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        return new SyncLaunchArguments
        {
            RunOnce = args.Any(argument => string.Equals(argument, "--once", StringComparison.OrdinalIgnoreCase)),
            ConfigurationArguments = [.. args.Where(argument => !string.Equals(argument, "--once", StringComparison.OrdinalIgnoreCase))]
        };
    }
}