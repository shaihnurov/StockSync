using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockSync.Infrastructure.Options;
using StockSync.Infrastructure.Wildberries.Http;

namespace StockSync.UnitTests.Wildberries;

/// <summary>
/// Проверяет маскирование секретов и общие ограничения HTTP-запросов
/// </summary>
public sealed class WbHttpHandlerTests
{
    /// <summary>
    /// Проверяет отсутствие токенов в логах и доступность исходного тела ответа
    /// </summary>
    [Fact]
    public async Task LoggingHandler_RedactsSecrets_AndPreservesBody()
    {
        var logger = new RecordingLogger<WbHttpLoggingHandler>();
        var options = Options.Create(new WbOptions
        {
            MarketplaceToken = "marketplace-secret-token",
            ContentToken = "content-secret-token"
        });

        using var http = new HttpClient(new WbHttpLoggingHandler(logger, options)
        {
            InnerHandler = new StubHttpMessageHandler(async (request, ct) =>
            {
                Assert.Equal("marketplace-secret-token", Assert.Single(request.Headers.GetValues("Authorization")));
                Assert.Equal("{\"stocks\":[]}", await request.Content!.ReadAsStringAsync(ct));

                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"message\":\"content-secret-token\"}", Encoding.UTF8, "application/json")
                };
                response.Headers.TryAddWithoutValidation("X-Request-Id", "request-123");
                return response;
            })
        });

        using var request = new HttpRequestMessage(HttpMethod.Put, "https://marketplace.example/api/v3/stocks/1")
        {
            Content = new StringContent("{\"stocks\":[]}", Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("Authorization", "marketplace-secret-token");
        request.Headers.TryAddWithoutValidation("X-Test", "header-value");

        using var response = await http.SendAsync(request);
        var responseBody = await response.Content.ReadAsStringAsync();
        var logs = string.Join("\n", logger.Messages);

        Assert.Contains("content-secret-token", responseBody);
        Assert.Contains("Authorization: ***", logs);
        Assert.Contains("X-Test: header-value", logs);
        Assert.Contains("X-Request-Id: request-123", logs, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("{\"stocks\":[]}", logs);
        Assert.Contains("{\"message\":\"***\"}", logs);
        Assert.DoesNotContain("marketplace-secret-token", logs);
        Assert.DoesNotContain("content-secret-token", logs);
    }

    /// <summary>
    /// Проверяет общий интервал между запросами двух разных HTTP-клиентов
    /// </summary>
    [Fact]
    public async Task RateLimiter_TwoClients_UsesSharedInterval()
    {
        var timeProvider = TimeProvider.System;
        using var limiter = new WbRequestRateLimiter(Options.Create(new WbOptions { MaxRequestsPerSecond = 1 }), timeProvider);

        var starts = new ConcurrentQueue<long>();

        using var first = CreateRateLimitedClient(limiter, timeProvider, starts);
        using var second = CreateRateLimitedClient(limiter, timeProvider, starts);

        var responses = await Task.WhenAll(first.GetAsync("https://marketplace.example/api/v3/warehouses"),
            second.GetAsync("https://content.example/content/v2/get/cards/list"));

        foreach (var response in responses)
            response.Dispose();

        var timestamps = starts.ToArray();

        Assert.Equal(2, timestamps.Length);
        Assert.True(timeProvider.GetElapsedTime(timestamps[0], timestamps[1]) >= TimeSpan.FromMilliseconds(1400));
    }

    /// <summary>
    /// Проверяет дополнительную задержку после успешного ответа с исчерпанным лимитом запросов
    /// </summary>
    [Fact]
    public async Task RateLimitHandler_ExhaustedLimit_DefersNextRequest()
    {
        var timeProvider = TimeProvider.System;

        using var limiter = new WbRequestRateLimiter(
            Options.Create(new WbOptions
            {
                MaxRequestsPerSecond = 1,
                MinRequestIntervalMilliseconds = 1500
            }), timeProvider);

        var starts = new ConcurrentQueue<long>();

        using var first = new HttpClient(new WbRateLimitHandler(limiter, timeProvider)
        {
            InnerHandler = new StubHttpMessageHandler(
                async (_, ct) =>
                {
                    await Task.Delay(350, ct);

                    var response = new HttpResponseMessage(HttpStatusCode.OK);
                    response.Headers.TryAddWithoutValidation("X-Ratelimit-Remaining", "0");

                    return response;
                })
        });

        using var second = CreateRateLimitedClient(limiter, timeProvider, starts);
        using var firstResponse = await first.GetAsync("https://marketplace.example/api/v3/warehouses");

        var afterResponse = timeProvider.GetTimestamp();

        using var secondResponse = await second.GetAsync("https://marketplace.example/api/v3/stocks/1");

        var elapsed = timeProvider.GetElapsedTime(afterResponse, Assert.Single(starts));

        Assert.True(elapsed >= TimeSpan.FromMilliseconds(1400));
    }

    /// <summary>
    /// Проверяет отмену операции в очереди ограничителя запросов
    /// </summary>
    [Fact]
    public async Task RateLimiter_CancellationInQueue_ThrowsCancellation()
    {
        using var limiter = new WbRequestRateLimiter(Options.Create(new WbOptions { MaxRequestsPerSecond = 1 }), TimeProvider.System);

        await limiter.WaitAsync(CancellationToken.None);

        using var cancellation = new CancellationTokenSource();
        var waiting = limiter.WaitAsync(cancellation.Token);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    /// <summary>
    /// Проверяет дополнительную паузу после ошибки 4XX
    /// </summary>
    [Fact]
    public async Task RateLimitHandler_ClientError_DefersNextRequest()
    {
        var timeProvider = TimeProvider.System;
        using var limiter = new WbRequestRateLimiter(Options.Create(new WbOptions { MaxRequestsPerSecond = 1 }), timeProvider);
        var starts = new ConcurrentQueue<long>();

        using var first = new HttpClient(new WbRateLimitHandler(limiter, timeProvider)
        {
            InnerHandler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)))
        });
        using var second = CreateRateLimitedClient(limiter, timeProvider, starts);

        using var error = await first.GetAsync("https://marketplace.example/api/v3/stocks/1");
        var afterError = timeProvider.GetTimestamp();

        using var result = await second.GetAsync("https://marketplace.example/api/v3/warehouses");

        Assert.True(timeProvider.GetElapsedTime(afterError, Assert.Single(starts)) >= TimeSpan.FromMilliseconds(1900));
    }

    /// <summary>
    /// Создаёт тестовый HTTP-клиент, использующий общий ограничитель запросов
    /// </summary>
    private static HttpClient CreateRateLimitedClient(WbRequestRateLimiter limiter, TimeProvider timeProvider, ConcurrentQueue<long> starts) =>
        new(new WbRateLimitHandler(limiter, timeProvider)
        {
            InnerHandler = new StubHttpMessageHandler((_, _) =>
            {
                starts.Enqueue(timeProvider.GetTimestamp());
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            })
        });

    /// <summary>
    /// Сохраняет отформатированные сообщения логирования для проверки
    /// </summary>
    private sealed class RecordingLogger<T> : ILogger<T>
    {
        /// <summary>
        /// Полученные сообщения логирования
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <summary>
        /// Возвращает пустую область логирования
        /// </summary>
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <summary>
        /// Разрешает запись сообщений всех уровней
        /// </summary>
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <summary>
        /// Сохраняет сформированное сообщение логирования
        /// </summary>
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }
}