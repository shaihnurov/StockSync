using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;

namespace StockSync.Application.Common.Behaviors;

/// <summary>
/// Выполняет логирование обработки запросов MediatR и измеряет продолжительность их выполнения
/// </summary>
public sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger) : IPipelineBehavior<TRequest, TResponse> 
    where TRequest : notnull
{
    /// <summary>
    /// Выполняет обработку запроса с логированием результата
    /// </summary>
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var requestName = typeof(TRequest).Name;
        var stopwatch = Stopwatch.StartNew();

        logger.LogInformation("Начата обработка запроса {RequestName}", requestName);

        try
        {
            var response = await next(ct);

            logger.LogInformation("Запрос {RequestName} обработан за {ElapsedMilliseconds} мс", requestName, stopwatch.ElapsedMilliseconds);

            return response;
        }
        catch (OperationCanceledException)  when (ct.IsCancellationRequested)
        {
            logger.LogInformation("Обработка запроса {RequestName} отменена", requestName);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError("Ошибка обработки запроса {RequestName} " + "Тип ошибки: {ExceptionType} Время: {ElapsedMilliseconds} мс", requestName, exception.GetType().Name, stopwatch.ElapsedMilliseconds);
            throw;
        }
    }
}