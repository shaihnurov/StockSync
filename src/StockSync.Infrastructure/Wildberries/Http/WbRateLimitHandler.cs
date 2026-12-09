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
    /// Ожидает разрешение на отправку запроса и учитывает ограничения частоты из ответа API
    /// </summary>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        await _limiter.WaitAsync(ct);

        var response = await base.SendAsync(request, ct);

        if (response.Headers.TryGetValues("X-Ratelimit-Remaining", out var remainingValues) && remainingValues.Any(value => value.Trim() == "0"))
            _limiter.Defer(_limiter.MinimumInterval);

        if ((int)response.StatusCode is >= 400 and < 500)
            _limiter.Defer(TimeSpan.FromSeconds(2));

        if (WbErrorParser.GetRetryAfter(response.Headers, _timeProvider) is { } retryAfter)
            _limiter.Defer(retryAfter);

        return response;
    }
}