using Serilog;
using StockSync.Application.Extensions;
using StockSync.Infrastructure.Extensions;
using StockSync.Persistence.Extensions;

namespace StockSync.API.Extensions;

/// <summary>
/// Регистрирует общие зависимости для поддерживаемых режимов запуска
/// </summary>
public static class HostServiceExtensions
{
    /// <summary>
    /// Подключает логирование слои приложения и фоновый сервис синхронизации
    /// </summary>
    public static IHostApplicationBuilder AddStockSync(this IHostApplicationBuilder builder, bool runOnce)
    {
        builder.Services.AddSerilog((services, configuration) =>
        {
            configuration.ReadFrom.Configuration(builder.Configuration).ReadFrom.Services(services);
        });

        builder.Services.AddApplication();

        builder.Services.AddInfrastructure(builder.Configuration);

        builder.Services.AddPersistence(builder.Configuration, builder.Environment.ContentRootPath);

        builder.Services.AddSyncBackgroundService(runOnce);

        return builder;
    }
}