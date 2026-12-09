using System.Diagnostics;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockSync.Infrastructure.Options;

namespace StockSync.Infrastructure.Wildberries.Http;

/// <summary>
/// Логирует HTTP-запросы и ответы Wildberries с маскированием секретов
/// </summary>
public sealed class WbHttpLoggingHandler(ILogger<WbHttpLoggingHandler> logger, IOptions<WbOptions> options) : DelegatingHandler
{
    /// <summary>
    /// Логгер HTTP-взаимодействия с Wildberries
    /// </summary>
    private readonly ILogger<WbHttpLoggingHandler> _logger = logger;

    /// <summary>
    /// Секретные значения, исключаемые из всех текстовых полей логов
    /// </summary>
    private readonly string[] _secrets = [.. new[] { options.Value.MarketplaceToken, options.Value.ContentToken }
            .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.Ordinal).OrderByDescending(value => value.Length)];

    /// <summary>
    /// Названия заголовков, значения которых не должны попадать в логи
    /// </summary>
    private static readonly HashSet<string> SensitiveHeaders = new(["Authorization", "Proxy-Authorization", "Cookie", "Set-Cookie", "X-Api-Key", "Api-Key"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Логирует метод, адрес, заголовки и тело запроса и ответа
    /// </summary>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var requestBody = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);

            _logger.LogInformation("WB HTTP запрос: {Method} {Url}\nЗаголовки: {Headers}\nТело: {Body}", request.Method.Method,
                Redact(request.RequestUri?.ToString() ?? string.Empty), FormatHeaders(request.Headers, request.Content?.Headers),
                Redact(requestBody));

            var response = await base.SendAsync(request, cancellationToken);

            try
            {
                var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

                _logger.LogInformation("WB HTTP ответ: {Method} {Url} → {StatusCode}, {ElapsedMilliseconds} мс\nЗаголовки: {Headers}\nТело: {Body}",
                    request.Method.Method, Redact(request.RequestUri?.ToString() ?? string.Empty), (int)response.StatusCode, stopwatch.ElapsedMilliseconds,
                    FormatHeaders(response.Headers, response.Content.Headers), Redact(responseBody));

                return response;
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("WB HTTP запрос отменён или истекло время ожидания: {Method} {Url}",
                request.Method.Method, Redact(request.RequestUri?.ToString() ?? string.Empty));
            throw;
        }
        catch (HttpRequestException exception)
        {
            _logger.LogError("WB HTTP ошибка: {Method} {Url}\n" + "Категория ошибки: {HttpRequestError}\n" + "Сообщение: {ErrorMessage}\n" +
                "Вложенное исключение: {InnerExceptionType}\n" + "Причина: {InnerExceptionMessage}\n" + "Продолжительность: {ElapsedMilliseconds} мс",
                request.Method.Method, Redact(request.RequestUri?.ToString() ?? string.Empty),
                exception.HttpRequestError, Redact(exception.Message),
                exception.InnerException?.GetType().Name, Redact(exception.InnerException?.Message ?? string.Empty),
                stopwatch.ElapsedMilliseconds);

            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError("WB HTTP ошибка: {Method} {Url}, {ExceptionType}, {ElapsedMilliseconds} мс", request.Method.Method, 
                Redact(request.RequestUri?.ToString() ?? string.Empty), exception.GetType().Name, stopwatch.ElapsedMilliseconds);
            throw;
        }
    }

    /// <summary>
    /// Формирует текст заголовков с маскированием конфиденциальных значений
    /// </summary>
    private string FormatHeaders(HttpHeaders headers, HttpHeaders? contentHeaders)
    {
        var allHeaders = contentHeaders is null ? headers.AsEnumerable() : headers.Concat(contentHeaders);

        return string.Join("\n", allHeaders.Select(header =>
            $"{header.Key}: {(SensitiveHeaders.Contains(header.Key) ? "***" : Redact(string.Join(", ", header.Value)))}"));
    }

    /// <summary>
    /// Удаляет известные секретные значения из текста перед логированием
    /// </summary>
    private string Redact(string value)
    {
        foreach (var secret in _secrets)
            value = value.Replace(secret, "***", StringComparison.Ordinal);

        return value;
    }
}