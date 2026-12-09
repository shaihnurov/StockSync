using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StockSync.Application.Common.Interfaces;
using StockSync.Infrastructure.Options;
using StockSync.Infrastructure.Wildberries.Clients;
using StockSync.Infrastructure.Wildberries.Http;

namespace StockSync.Infrastructure.Extensions;

/// <summary>
/// Методы регистрации HTTP-клиентов Wildberries
/// </summary>
public static class WildberriesServiceExtensions
{
    /// <summary>
    /// Регистрирует клиентов Wildberries, общий ограничитель и обработчики запросов
    /// </summary>
    public static IServiceCollection AddWildberriesClients(this IServiceCollection services)
    {
        services.AddSingleton<WbRequestRateLimiter>();
        services.AddTransient<WbHttpLoggingHandler>();
        services.AddTransient<WbRateLimitHandler>();

        Configure(services.AddHttpClient<IWbContentClient, WbContentClient>((provider, client) => ConfigureClient(client,
                provider.GetRequiredService<IOptions<WbOptions>>().Value.ContentBaseUrl)));

        Configure(services.AddHttpClient<IWbWarehousesClient, WbWarehousesClient>((provider, client) => ConfigureClient(client,
                provider.GetRequiredService<IOptions<WbOptions>>().Value.MarketplaceBaseUrl)));

        Configure(services.AddHttpClient<IWbStocksClient, WbStocksClient>((provider, client) => ConfigureClient(client,
                provider.GetRequiredService<IOptions<WbOptions>>().Value.MarketplaceBaseUrl)));

        return services;
    }

    /// <summary>
    /// Настраивает базовый адрес и таймаут HTTP-клиента
    /// </summary>
    private static void ConfigureClient(HttpClient client, string baseUrl)
    {
        client.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
        client.Timeout = TimeSpan.FromSeconds(60);
    }

    /// <summary>
    /// Настраивает транспорт и последовательность HTTP обработчиков
    /// </summary>
    private static void Configure(IHttpClientBuilder builder)
    {
        builder.ConfigurePrimaryHttpMessageHandler(provider =>
            new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseProxy = provider.GetRequiredService<IOptions<WbOptions>>().Value.UseProxy
            }).RemoveAllLoggers().AddHttpMessageHandler<WbHttpLoggingHandler>().AddHttpMessageHandler<WbRateLimitHandler>();
    }
}