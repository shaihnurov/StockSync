using Microsoft.Extensions.Options;
using StockSync.Infrastructure.Options;

namespace StockSync.Infrastructure.Wildberries.Http;

/// <summary>
/// Ограничивает частоту начала запросов Wildberries для всех клиентов приложения
/// </summary>
public sealed class WbRequestRateLimiter : IDisposable
{
    /// <summary>
    /// Источник монотонного времени
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Минимальный интервал между началами HTTP-запросов
    /// </summary>
    private readonly TimeSpan _interval;

    /// <summary>
    /// Возвращает минимальный интервал между HTTP-запросами
    /// </summary>
    public TimeSpan MinimumInterval => _interval;

    /// <summary>
    /// Семафор для последовательной выдачи разрешений на отправку
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// Объект синхронизации состояния ограничения частоты
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// Монотонная отметка времени начала последнего запроса
    /// </summary>
    private long? _lastStart;

    /// <summary>
    /// Монотонная отметка начала дополнительного ограничения
    /// </summary>
    private long? _blockedAt;

    /// <summary>
    /// Продолжительность дополнительного ограничения после ошибки API
    /// </summary>
    private TimeSpan _blockedDuration;

    /// <summary>
    /// Создаёт общий ограничитель запросов с учётом настроенной частоты и минимального интервала
    /// </summary>
    public WbRequestRateLimiter(IOptions<WbOptions> options, TimeProvider timeProvider)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Value.MaxRequestsPerSecond);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Value.MinRequestIntervalMilliseconds);

        _timeProvider = timeProvider;

        _interval = TimeSpan.FromMilliseconds(Math.Max(1000.0 / options.Value.MaxRequestsPerSecond, 
            Math.Max(750, options.Value.MinRequestIntervalMilliseconds)));
    }

    /// <summary>
    /// Асинхронно ожидает разрешение на начало следующего HTTP-запроса
    /// </summary>
    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                TimeSpan remaining;

                lock (_sync)
                {
                    var now = _timeProvider.GetTimestamp();
                    var intervalRemaining = _lastStart is { } last ? _interval - _timeProvider.GetElapsedTime(last, now) : TimeSpan.Zero;
                    var blockedRemaining = _blockedAt is { } blocked ? _blockedDuration - _timeProvider.GetElapsedTime(blocked, now) : TimeSpan.Zero;

                    remaining = intervalRemaining > blockedRemaining ? intervalRemaining : blockedRemaining;

                    if (remaining <= TimeSpan.Zero)
                    {
                        _lastStart = now;
                        return;
                    }
                }

                var delay = remaining > TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : remaining;
                await Task.Delay(delay, _timeProvider, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Приостанавливает выдачу разрешений на указанное время, не сокращая текущую паузу
    /// </summary>
    public void Defer(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
            return;

        lock (_sync)
        {
            var now = _timeProvider.GetTimestamp();
            var remaining = _blockedAt is { } blocked ? _blockedDuration - _timeProvider.GetElapsedTime(blocked, now) : TimeSpan.Zero;

            if (duration > remaining)
            {
                _blockedAt = now;
                _blockedDuration = duration;
            }
        }
    }

    /// <summary>
    /// Освобождает ресурсы ограничителя запросов
    /// </summary>
    public void Dispose() => _gate.Dispose();
}