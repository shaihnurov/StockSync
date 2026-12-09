using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StockSync.Application.Common.Interfaces;
using StockSync.Application.Common.Options;
using StockSync.Infrastructure.BackgroundServices;
using StockSync.Infrastructure.Files;
using StockSync.Infrastructure.Hosting;
using StockSync.Infrastructure.Options;

namespace StockSync.Infrastructure.Extensions;

/// <summary>
/// Методы регистрации зависимостей слоя Infrastructure
/// </summary>
public static class InfrastructureServiceExtensions
{
    /// <summary>
    /// Регистрирует сервисы и настройки слоя Infrastructure
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<WbOptions>().Bind(configuration.GetSection(WbOptions.SectionName))
            .Validate(options => IsValidUrl(options.ContentBaseUrl) && IsValidUrl(options.MarketplaceBaseUrl) &&
                IsValidUrl(options.CommonBaseUrl), "Некорректные адреса API Wildberries")
            .Validate(options => options.MaxRequestsPerSecond > 0, "Лимит запросов должен быть положительным")
            .Validate(options => options.WarehouseId is null or > 0, "Идентификатор склада должен быть положительным")
            .Validate(options => options.MinRequestIntervalMilliseconds > 0, "Минимальный интервал между запросами должен быть положительным")
            .ValidateOnStart();

        services.AddOptions<WarehouseSelectionOptions>().Bind(configuration.GetSection(WarehouseSelectionOptions.SectionName));

        services.AddOptions<SyncOptions>().Bind(configuration.GetSection(SyncOptions.SectionName))
            .Validate(options => !string.IsNullOrWhiteSpace(options.FilePath), "Не указан путь к файлу остатков")
            .Validate(options => options.BatchSize is > 0 and <= 1000, "Размер батча должен быть от 1 до 1000")
            .Validate(options =>
                options.IntervalSeconds > 0 &&
                options.StaleAfterMinutes > 0 &&
                options.MaxParallelism > 0 &&
                options.RetryMaxDelaySeconds > 0 &&
                options.MappingRefreshMinutes > 0 &&
                options.OnceMaxAttempts > 0 &&
                options.OnceTimeoutSeconds > 0,
                "Параметры синхронизации должны быть положительными")
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IStockFileReader, CsvStockFileReader>();
        services.AddWildberriesClients();

        return services;
    }

    /// <summary>
    /// Регистрирует фоновый сервис синхронизации и настройки режима его выполнения
    /// </summary>
    public static IServiceCollection AddSyncBackgroundService( this IServiceCollection services, bool runOnce)
    {
        services.AddSingleton(new SyncLaunchOptions
        {
            RunOnce = runOnce
        });

        services.AddSingleton<SyncExecutionState>();
        services.AddHostedService<SyncBackgroundService>();

        return services;
    }

    /// <summary>
    /// Проверяет корректность абсолютного HTTP-адреса
    /// </summary>
    private static bool IsValidUrl(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && !string.IsNullOrWhiteSpace(uri.Host) && string.IsNullOrEmpty(uri.UserInfo);
    }
}