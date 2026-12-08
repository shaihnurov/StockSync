using System.Net;
using System.Text.Json;
using StockSync.Application.Common.Models.Wildberries;

namespace StockSync.Infrastructure.Wildberries.Http;

/// <summary>
/// Выполняет HTTP-запросы Wildberries, проверяет авторизацию и обрабатывает результаты
/// </summary>
internal sealed class WbHttpTransport(HttpClient client, string token, TimeProvider timeProvider)
{
    /// <summary>
    /// HTTP-клиент для соответствующего API Wildberries
    /// </summary>
    private readonly HttpClient _client = client;

    /// <summary>
    /// Токен соответствующей категории API
    /// </summary>
    private readonly string _token = token;

    /// <summary>
    /// Источник времени для обработки заголовков повторных попыток
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider;

    /// <summary>
    /// Выполняет запрос и возвращает результат с десериализованными данными при необходимости
    /// </summary>
    public async Task<WbResult<T>> SendAsync<T>(HttpRequestMessage request, HttpStatusCode expectedStatus, bool readBody, 
        CancellationToken ct) where T : class
    {
        ct.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(_token) || _token.Contains('\r') || _token.Contains('\n'))
            return Failure<T>(WbFailureKind.Configuration, "Не задан или некорректен токен Wildberries");

        var baseAddress = _client.BaseAddress;

        if (baseAddress is null || !baseAddress.IsAbsoluteUri || (baseAddress.Scheme != Uri.UriSchemeHttps && 
            !(baseAddress.Scheme == Uri.UriSchemeHttp && baseAddress.IsLoopback)) ||
            !string.IsNullOrEmpty(baseAddress.UserInfo) ||
            request.RequestUri is null || request.RequestUri.IsAbsoluteUri ||
            !Uri.TryCreate(baseAddress, request.RequestUri, out var destination) ||
            !string.Equals(baseAddress.Authority, destination.Authority, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(baseAddress.Scheme, destination.Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return Failure<T>(WbFailureKind.Configuration, "Некорректный адрес API Wildberries");
        }

        request.Headers.TryAddWithoutValidation("Authorization", _token);

        int? status = null;

        try
        {
            using var response = await _client.SendAsync(request, ct);
            status = (int)response.StatusCode;

            if (response.StatusCode != expectedStatus)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                var errors = WbErrorParser.Parse(body, status.Value, WbErrorParser.GetRequestId(response.Headers));

                return new WbResult<T>
                {
                    FailureKind = response.IsSuccessStatusCode ? WbFailureKind.InvalidResponse : WbFailureKind.Http,
                    HttpStatusCode = status,
                    RetryAfter = WbErrorParser.GetRetryAfter(response.Headers, _timeProvider),
                    Errors = [.. errors.Select(RedactError)]
                };
            }

            T? data = null;

            if (readBody)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                data = JsonSerializer.Deserialize<T>(body);

                if (data is null)
                    return Failure<T>(WbFailureKind.InvalidResponse,"API вернул пустой JSON-ответ", status);
            }

            return new WbResult<T>
            {
                FailureKind = WbFailureKind.None,
                HttpStatusCode = status,
                Data = data
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Failure<T>(WbFailureKind.Timeout, "Превышено время ожидания ответа Wildberries", status);
        }
        catch (HttpRequestException)
        {
            ct.ThrowIfCancellationRequested();
            return Failure<T>(WbFailureKind.Network, "Ошибка HTTP-соединения с Wildberries", status);
        }
        catch (IOException)
        {
            ct.ThrowIfCancellationRequested();
            return Failure<T>(WbFailureKind.Network, "Ошибка чтения ответа Wildberries", status);
        }
        catch (JsonException)
        {
            return Failure<T>(WbFailureKind.InvalidResponse, "API вернул JSON, не соответствующий контракту", status);
        }
    }

    /// <summary>
    /// Создаёт типизированный результат ошибки без HTTP-ответа или данных
    /// </summary>
    public static WbResult<T> Failure<T>(WbFailureKind kind, string message, int? status = null) where T : class
    {
        return new WbResult<T>
        {
            FailureKind = kind,
            HttpStatusCode = status,
            Errors = [new WbError { Message = message }]
        };
    }

    /// <summary>
    /// Переносит сведения об ошибке в результат другого типа
    /// </summary>
    public static WbResult<T> ConvertFailure<T>(WbResult result) where T : class
    {
        return new WbResult<T>
        {
            FailureKind = result.FailureKind,
            HttpStatusCode = result.HttpStatusCode,
            RetryAfter = result.RetryAfter,
            Errors = result.Errors
        };
    }

    /// <summary>
    /// Исключает токен из строковых данных ошибки до передачи в Application
    /// </summary>
    private WbError RedactError(WbError error)
    {
        return error with
        {
            Code = Redact(error.Code),
            Message = Redact(error.Message)!,
            RequestId = Redact(error.RequestId),
            Items = error.Items.Select(item => item with { Barcode = Redact(item.Barcode) }).ToArray()
        };
    }

    /// <summary>
    /// Маскирует точное значение токена в строке
    /// </summary>
    private string? Redact(string? value) => value?.Replace(_token, "***", StringComparison.Ordinal);
}