using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockSync.Application.Common.Options;
using StockSync.Application.Features.Stocks;
using StockSync.Domain.Entities;
using StockSync.Infrastructure.Hosting;

namespace StockSync.Infrastructure.BackgroundServices;

/// <summary>
/// Запускает последовательные проходы синхронизации по расписанию или один проход в режиме --once
/// </summary>
public sealed class SyncBackgroundService(IServiceScopeFactory scopeFactory, IOptions<SyncOptions> options, SyncLaunchOptions launchOptions, 
    SyncExecutionState executionState, IHostApplicationLifetime lifetime, IHostEnvironment environment, TimeProvider clock,
    ILogger<SyncBackgroundService> logger) : BackgroundService
{
    /// <summary>
    /// Настройки интервала и пути к CSV-файлу
    /// </summary>
    private readonly SyncOptions _options = options.Value;

    /// <summary>
    /// Выбирает режим выполнения и связывает отмену сервиса с остановкой приложения
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, lifetime.ApplicationStopping);

        try
        {
            await WaitForApplicationStartedAsync(linked.Token);

            if (launchOptions.RunOnce)
            {
                await RunOnceAsync(linked.Token);
                return;
            }

            await RunContinuouslyAsync(linked.Token);
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            if (launchOptions.RunOnce)
            {
                executionState.SetExitCode(SyncExitCode.Cancelled);
                lifetime.StopApplication();
            }

            logger.LogInformation("Фоновая синхронизация остановлена");
        }
    }

    /// <summary>
    /// Асинхронно ожидает успешного запуска хоста или отмены
    /// </summary>
    private async Task WaitForApplicationStartedAsync(CancellationToken cancellationToken)
    {
        if (lifetime.ApplicationStarted.IsCancellationRequested)
            return;

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await started.Task.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Выполняет только один логический проход, сохраняет код результата и останавливает хост
    /// </summary>
    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            var run = await ExecutePassAsync(true, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            executionState.SetExitCode(run.Success == true ? SyncExitCode.Success : SyncExitCode.Failed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            executionState.SetExitCode(SyncExitCode.Cancelled);
            logger.LogInformation("Однократная синхронизация отменена");
        }
        catch (Exception exception)
        {
            executionState.SetExitCode(SyncExitCode.Failed);
            logger.LogError("Однократная синхронизация прервана: {ErrorType}", exception.GetType().Name);
        }
        finally
        {
            lifetime.StopApplication();
        }
    }

    /// <summary>
    /// Запускает первый проход сразу, а последующие по интервалу без перекрытия и накопления пропущенных запусков
    /// </summary>
    private async Task RunContinuouslyAsync(CancellationToken cancellationToken)
    {
        var interval = TimeSpan.FromSeconds(_options.IntervalSeconds);

        while (!cancellationToken.IsCancellationRequested)
        {
            var startedAt = clock.GetTimestamp();

            try
            {
                await ExecutePassAsync(false, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError("Фоновый проход синхронизации прерван: {ErrorType}", exception.GetType().Name);
            }

            var elapsed = clock.GetElapsedTime(startedAt);
            var delay = TimeSpan.FromTicks(interval.Ticks - elapsed.Ticks % interval.Ticks);
            await Task.Delay(delay, clock, cancellationToken);
        }
    }

    /// <summary>
    /// Создаёт отдельную область зависимостей, выполняет сценарий Application и журналирует итог
    /// </summary>
    private async Task<SyncRun> ExecutePassAsync(bool runOnce, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var filePath = Path.GetFullPath(_options.FilePath, environment.ContentRootPath);
        await using var scope = scopeFactory.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var run = await sender.Send(new SyncStocksCommand
        {
            FilePath = filePath,
            RunOnce = runOnce
        }, cancellationToken);

        logger.LogInformation("Проход {RunId} завершён. Режим: {Mode}; попыток: {Attempts}; обновлено: {UpdatedCount}; ошибок: {FailedCount}; успех: {Success}",
            run.Id, run.Mode, run.Attempts, run.UpdatedCount, run.FailedCount, run.Success);

        return run;
    }
}