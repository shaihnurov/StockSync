namespace StockSync.Infrastructure.Wildberries.Http;

/// <summary>
/// Ограничивает частоту физической отправки HTTP-запросов Wildberries
/// </summary>
public sealed class WbRateLimitHandler(WbRequestRateLimiter limiter, TimeProvider timeProvider) : DelegatingHandler
{
    /// <summary>
    /// Общий ограничитель частоты запросов
    /// </summary>
    private readonly WbRequestRateLimiter _limiter = limiter;

    /// <summary>
    /// Источник времени для обработки заголовков повторных попыток
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider;

    /// <summary>
    /// Ожидает разрешение на отправку и учитывает дополнительную задержку после ответа
    /// </summary>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await _limiter.WaitAsync(cancellationToken);

        var response = await base.SendAsync(request, cancellationToken);

        if ((int)response.StatusCode is >= 400 and < 500)
            // Согласно Swagger 4XX marketplace учитывается как 10 запросов:
            // 10 * 200 мс = 2 секунды. Используем консервативную общую паузу
            _limiter.Defer(TimeSpan.FromSeconds(2));

        if (WbErrorParser.GetRetryAfter(response.Headers, _timeProvider) is { } retryAfter)
            _limiter.Defer(retryAfter);

        return response;
    }
}