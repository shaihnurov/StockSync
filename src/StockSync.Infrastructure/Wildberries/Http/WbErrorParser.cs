using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using StockSync.Application.Common.Models.Wildberries;

namespace StockSync.Infrastructure.Wildberries.Http;

/// <summary>
/// Преобразует ошибки API Wildberries в унифицированные модели Application
/// </summary>
internal static class WbErrorParser
{
    /// <summary>
    /// Разбирает объект ошибки, problem JSON или массив ошибок товарных позиций
    /// </summary>
    public static IReadOnlyList<WbError> Parse(string body, int httpStatus, string? requestId)
    {
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;

                if (root.ValueKind == JsonValueKind.Object)
                    return [ParseError(root, httpStatus, requestId)];

                if (root.ValueKind == JsonValueKind.Array)
                {
                    var errors = root.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.Object ? ParseError(item, httpStatus, requestId) 
                        : new WbError
                        {
                            Message = $"Неизвестный элемент массива ошибок HTTP {httpStatus}.",
                            RequestId = requestId
                        }).ToArray();

                    if (errors.Length > 0)
                        return errors;
                }
            }
            catch (JsonException)
            {
                // Тело ошибки может быть пустым, HTML или обычным текстом
            }
        }

        return [new WbError
        {
            Message = $"Wildberries вернул HTTP {httpStatus}",
            RequestId = requestId
        }];
    }

    /// <summary>
    /// Определяет рекомендованную сервером задержку повторной попытки
    /// </summary>
    public static TimeSpan? GetRetryAfter(HttpResponseHeaders headers, TimeProvider timeProvider)
    {
        var standard = headers.RetryAfter;
        TimeSpan? delay = standard?.Delta;

        if (standard?.Date is { } date)
            delay = date - timeProvider.GetUtcNow();

        if (headers.TryGetValues("X-Ratelimit-Retry", out var values) && long.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, 
            out var seconds) && seconds >= 0 && seconds <= int.MaxValue)
        {
            var wbDelay = TimeSpan.FromSeconds(seconds);
            if (delay is null || wbDelay > delay.Value)
                delay = wbDelay;
        }

        return delay is { } value && value < TimeSpan.Zero ? TimeSpan.Zero : delay;
    }

    /// <summary>
    /// Получает идентификатор запроса из заголовков ответа
    /// </summary>
    public static string? GetRequestId(HttpResponseHeaders headers) 
        => headers.TryGetValues("X-Request-Id", out var values) ? values.FirstOrDefault() : null;

    /// <summary>
    /// Разбирает один объект ошибки и относящиеся к нему товарные позиции
    /// </summary>
    private static WbError ParseError(JsonElement element, int httpStatus, string? requestId)
    {
        var items = new List<WbErrorItem>();

        if (element.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in data.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object))
            {
                items.Add(new WbErrorItem
                {
                    ChrtId = item.TryGetProperty("chrtId", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetUInt64(out var chrtId) 
                        ? chrtId : null,
                    Amount = item.TryGetProperty("amount", out var amount) && amount.ValueKind == JsonValueKind.Number && amount.TryGetInt32(out var count) 
                        ? count : null,
                    Barcode = GetText(item, "sku")
                });
            }
        }

        return new WbError
        {
            Code = GetText(element, "code"),
            Message = GetText(element, "message") ?? GetText(element, "detail") ?? GetText(element, "title") ?? $"Wildberries вернул HTTP {httpStatus}",
            RequestId = GetText(element, "requestId") ?? requestId,
            Items = items
        };
    }

    /// <summary>
    /// Получает строковое или числовое значение свойства объекта JSON
    /// </summary>
    private static string? GetText(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value))
            return null;

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
    }
}