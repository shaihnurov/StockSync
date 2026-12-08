using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using StockSync.Application.Common.Behaviors;

namespace StockSync.Application.Extensions;

/// <summary>
/// Методы регистрации зависимостей слоя Application
/// </summary>
public static class ApplicationServiceExtensions
{
    /// <summary>
    /// Регистрирует сервисы слоя Application
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(ApplicationServiceExtensions).Assembly;

        services.AddMediatR(configuration =>
        {
            configuration.RegisterServicesFromAssembly(assembly);
            configuration.AddOpenBehavior(typeof(LoggingBehavior<,>));
            configuration.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly);

        return services;
    }
}