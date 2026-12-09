using System.Collections.Concurrent;
using System.Threading.Channels;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using StockSync.Infrastructure.BackgroundServices;
using StockSync.Infrastructure.Hosting;
using StockSync.Application.Common.Options;
using StockSync.Application.Features.Stocks;
using StockSync.Domain.Entities;
using Xunit;

namespace StockSync.UnitTests.Hosting;

/// <summary>
/// Проверяет интервалы, области зависимостей, коды завершения и отмену фоновой синхронизации
/// </summary>
public sealed class SyncBackgroundServiceTests
{
    /// <summary>
    /// Максимальное реальное время ожидания сигналов в тестах
    /// </summary>
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Проверяет однократный запуск при успешном и неуспешном результате
    /// </summary>
    [Theory]
    [InlineData(true, SyncExitCode.Success)]
    [InlineData(false, SyncExitCode.Failed)]
    [InlineData(null, SyncExitCode.Failed)]
    public async Task Once_SendsSingleCommandAndStopsHost(bool? success, SyncExitCode expected)
    {
        await using var fixture = new Fixture(true, (_, _) => Task.FromResult(new SyncRun { Success = success }));

        await fixture.StartAsync();
        await fixture.WaitForCompletionAsync();

        Assert.Equal(expected, fixture.State.ExitCode);
        var command = Assert.Single(fixture.Commands);
        Assert.True(command.RunOnce);
        Assert.Equal(Path.GetFullPath("exchange/stocks.csv", fixture.ContentRoot), command.FilePath);
        Assert.Equal(1, fixture.DisposedScopes);
        fixture.Lifetime.Received(1).StopApplication();
    }

    /// <summary>
    /// Проверяет ненулевой код при непредвиденном исключении в однократном режиме
    /// </summary>
    [Fact]
    public async Task Once_UnexpectedExceptionReturnsFailure()
    {
        await using var fixture = new Fixture(true, (_, _) => Task.FromException<SyncRun>(new InvalidOperationException()));

        await fixture.StartAsync();
        await fixture.WaitForCompletionAsync();

        Assert.Equal(SyncExitCode.Failed, fixture.State.ExitCode);
        Assert.Single(fixture.Commands);
        Assert.Equal(1, fixture.DisposedScopes);
        fixture.Lifetime.Received(1).StopApplication();
    }

    /// <summary>
    /// Проверяет передачу отмены активной синхронизации и код 130 при остановке
    /// </summary>
    [Fact]
    public async Task Once_CancellationReturnsCancelled()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var fixture = new Fixture(true, async (_, token) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new SyncRun { Success = true };
        });

        await fixture.StartAsync();
        await entered.Task.WaitAsync(TestTimeout);
        fixture.Lifetime.StopApplication();
        await fixture.WaitForCompletionAsync();

        Assert.Equal(SyncExitCode.Cancelled, fixture.State.ExitCode);
        Assert.Single(fixture.Commands);
        Assert.Equal(1, fixture.DisposedScopes);
    }

    /// <summary>
    /// Проверяет немедленный первый проход, последующий запуск через минуту и отдельные области DI
    /// </summary>
    [Fact]
    public async Task Continuous_RunsImmediatelyThenAfterInterval()
    {
        await using var fixture = new Fixture(false, (_, _) => Task.FromResult(new SyncRun { Success = true }));

        await fixture.StartAsync();
        Assert.Equal(TimeSpan.FromSeconds(60), await fixture.Clock.NextDelayAsync());

        Assert.Single(fixture.Commands);
        Assert.Equal(1, fixture.DisposedScopes);

        fixture.Clock.Advance(TimeSpan.FromSeconds(59));
        Assert.Single(fixture.Commands);

        fixture.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(TimeSpan.FromSeconds(60), await fixture.Clock.NextDelayAsync());

        Assert.Equal(2, fixture.Commands.Count);
        Assert.All(fixture.Commands, command => Assert.False(command.RunOnce));
        Assert.Equal(2, fixture.CreatedScopes);
        Assert.Equal(2, fixture.DisposedScopes);

        await fixture.StopAsync();
        fixture.Lifetime.DidNotReceive().StopApplication();
    }

    /// <summary>
    /// Проверяет, что длинный проход не перекрывается с другими и пропущенные интервалы не восполняются
    /// </summary>
    [Fact]
    public async Task Continuous_LongPassSkipsMissedIntervals()
    {
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstResult = new TaskCompletionSource<SyncRun>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;

        await using var fixture = new Fixture(false, async (_, token) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                firstStarted.TrySetResult();
                return await firstResult.Task.WaitAsync(token);
            }

            return new SyncRun { Success = true };
        });

        await fixture.StartAsync();
        await firstStarted.Task.WaitAsync(TestTimeout);

        fixture.Clock.Advance(TimeSpan.FromSeconds(125));
        Assert.Single(fixture.Commands);

        firstResult.SetResult(new SyncRun { Success = true });
        Assert.Equal(TimeSpan.FromSeconds(55), await fixture.Clock.NextDelayAsync());
        Assert.Single(fixture.Commands);
        Assert.Equal(1, fixture.DisposedScopes);

        fixture.Clock.Advance(TimeSpan.FromSeconds(54));
        Assert.Single(fixture.Commands);

        fixture.Clock.Advance(TimeSpan.FromSeconds(1));
        await fixture.Clock.NextDelayAsync();

        Assert.Equal(2, fixture.Commands.Count);
        Assert.Equal(2, fixture.DisposedScopes);
        await fixture.StopAsync();
    }

    /// <summary>
    /// Проверяет продолжение фоновой работы после непредвиденного сбоя с соблюдением интервала
    /// </summary>
    [Fact]
    public async Task Continuous_RecoversAfterUnexpectedException()
    {
        var calls = 0;
        await using var fixture = new Fixture(false, (_, _) => Interlocked.Increment(ref calls) == 1 ? Task.FromException<SyncRun>(new InvalidOperationException()) 
            : Task.FromResult(new SyncRun { Success = true }));

        await fixture.StartAsync();
        Assert.Equal(TimeSpan.FromSeconds(60), await fixture.Clock.NextDelayAsync());
        Assert.Single(fixture.Commands);
        Assert.Equal(1, fixture.DisposedScopes);

        fixture.Clock.Advance(TimeSpan.FromSeconds(60));
        await fixture.Clock.NextDelayAsync();

        Assert.Equal(2, fixture.Commands.Count);
        Assert.Equal(2, fixture.DisposedScopes);
        await fixture.StopAsync();
    }

    /// <summary>
    /// Проверяет отмену выполняемого прохода и освобождение его области зависимостей при остановке сервиса
    /// </summary>
    [Fact]
    public async Task Continuous_StopCancelsActivePassAndDisposesScope()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observedCancellation = false;

        await using var fixture = new Fixture(false, async (_, token) =>
        {
            entered.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return new SyncRun { Success = true };
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                observedCancellation = true;
                throw;
            }
        });

        await fixture.StartAsync();
        await entered.Task.WaitAsync(TestTimeout);
        await fixture.StopAsync();

        Assert.True(observedCancellation);
        Assert.Single(fixture.Commands);
        Assert.Equal(1, fixture.DisposedScopes);
        fixture.Lifetime.DidNotReceive().StopApplication();
    }

    /// <summary>
    /// Проверяет отсутствие следующего прохода при отмене ожидания интервала
    /// </summary>
    [Fact]
    public async Task Continuous_StopDuringDelayDoesNotStartAnotherPass()
    {
        await using var fixture = new Fixture(false, (_, _) => Task.FromResult(new SyncRun { Success = true }));

        await fixture.StartAsync();
        await fixture.Clock.NextDelayAsync();
        await fixture.StopAsync();

        fixture.Clock.Advance(TimeSpan.FromMinutes(10));

        Assert.Single(fixture.Commands);
        Assert.Equal(1, fixture.DisposedScopes);
    }

    /// <summary>
    /// Проверяет отсутствие обращений к сценарию до успешного запуска хоста
    /// </summary>
    [Fact]
    public async Task Continuous_WaitsForApplicationStarted()
    {
        await using var fixture = new Fixture(false, (_, _) => Task.FromResult(new SyncRun { Success = true }), started: false);

        await fixture.StartAsync();
        await fixture.ApplicationStartedRead.Task.WaitAsync(TestTimeout);
        Assert.Empty(fixture.Commands);
        Assert.Equal(0, fixture.CreatedScopes);

        fixture.SignalApplicationStarted();
        await fixture.Clock.NextDelayAsync();
        Assert.Single(fixture.Commands);
        await fixture.StopAsync();
    }

    /// <summary>
    /// Проверяет отмену однократного режима ещё до завершения запуска хоста
    /// </summary>
    [Fact]
    public async Task Once_CancelBeforeStartupDoesNotExecutePass()
    {
        await using var fixture = new Fixture(true, (_, _) => Task.FromResult(new SyncRun { Success = true }), started: false);

        await fixture.StartAsync();
        await fixture.ApplicationStartedRead.Task.WaitAsync(TestTimeout);
        fixture.Lifetime.StopApplication();
        await fixture.WaitForCompletionAsync();

        Assert.Equal(SyncExitCode.Cancelled, fixture.State.ExitCode);
        Assert.Empty(fixture.Commands);
        Assert.Equal(0, fixture.CreatedScopes);
    }

    /// <summary>
    /// Проверяет работу настоящего Generic Host: один проход останавливает хост без HTTP-сервера
    /// </summary>
    [Fact]
    public async Task GenericHost_OnceCompletesAndStops()
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SyncStocksCommand>(), Arg.Any<CancellationToken>()).Returns(new SyncRun { Success = true });

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true
        });
        builder.Services.AddLogging();
        builder.Services.AddOptions<SyncOptions>().Configure(options => options.FilePath = "stocks.csv");
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(new SyncLaunchOptions { RunOnce = true });
        builder.Services.AddSingleton<SyncExecutionState>();
        builder.Services.AddScoped(_ => sender);
        builder.Services.AddHostedService<SyncBackgroundService>();

        using var host = builder.Build();
        var state = host.Services.GetRequiredService<SyncExecutionState>();
        using var timeout = new CancellationTokenSource(TestTimeout);

        await host.StartAsync(timeout.Token);
        await host.WaitForShutdownAsync(timeout.Token).WaitAsync(TestTimeout);

        Assert.Equal(SyncExitCode.Success, state.ExitCode);
        await sender.Received(1).Send(Arg.Is<SyncStocksCommand>(command => command.RunOnce), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Предоставляет управляемое время и сигналы создания таймеров для детерминированных тестов
    /// </summary>
    private sealed class TrackingClock : TimeProvider
    {
        /// <summary>
        /// Управляемые часы без ожидания реальных минут
        /// </summary>
        private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));

        /// <summary>
        /// Очередь сигналов о создании очередного ожидания
        /// </summary>
        private readonly Channel<TimeSpan> _delays = Channel.CreateUnbounded<TimeSpan>();

        /// <summary>
        /// Возвращает частоту монотонных часов
        /// </summary>
        public override long TimestampFrequency => _clock.TimestampFrequency;

        /// <summary>
        /// Возвращает текущее тестовое время UTC
        /// </summary>
        public override DateTimeOffset GetUtcNow() => _clock.GetUtcNow();

        /// <summary>
        /// Возвращает монотонную отметку тестового времени
        /// </summary>
        public override long GetTimestamp() => _clock.GetTimestamp();

        /// <summary>
        /// Создаёт таймер и сообщает тесту о начале ожидания
        /// </summary>
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = _clock.CreateTimer(callback, state, dueTime, period);
            _delays.Writer.TryWrite(dueTime);
            return timer;
        }

        /// <summary>
        /// Продвигает виртуальное время и активирует ожидающие таймеры
        /// </summary>
        public void Advance(TimeSpan amount) => _clock.Advance(amount);

        /// <summary>
        /// Ожидает создание очередного таймера с защитой от зависания теста
        /// </summary>
        public Task<TimeSpan> NextDelayAsync() => _delays.Reader.ReadAsync().AsTask().WaitAsync(TestTimeout);
    }

    /// <summary>
    /// Отслеживает асинхронное освобождение отдельной области зависимостей
    /// </summary>
    private sealed class ScopeProbe(Action onDispose) : IAsyncDisposable
    {
        /// <summary>
        /// Регистрирует освобождение области
        /// </summary>
        public ValueTask DisposeAsync()
        {
            onDispose();
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// Создаёт реальные области DI и подменяет сценарий Application для тестирования фонового сервиса
    /// </summary>
    private sealed class Fixture : IAsyncDisposable
    {
        /// <summary>
        /// Контейнер зависимостей с включённой проверкой областей
        /// </summary>
        private readonly ServiceProvider _provider;

        /// <summary>
        /// Источник сигнала остановки тестового хоста
        /// </summary>
        private readonly CancellationTokenSource _applicationStopping = new();

        /// <summary>
        /// Источник сигнала успешного запуска тестового хоста
        /// </summary>
        private readonly CancellationTokenSource _applicationStarted = new();

        /// <summary>
        /// Счётчик созданных областей
        /// </summary>
        private int _createdScopes;

        /// <summary>
        /// Счётчик освобождённых областей
        /// </summary>
        private int _disposedScopes;

        /// <summary>
        /// Тестируемый фоновый сервис
        /// </summary>
        private readonly SyncBackgroundService _worker;

        /// <summary>
        /// Команды, отправленные фоновым сервисом
        /// </summary>
        public ConcurrentQueue<SyncStocksCommand> Commands { get; } = new();

        /// <summary>
        /// Подменённые события жизненного цикла приложения
        /// </summary>
        public IHostApplicationLifetime Lifetime { get; } = Substitute.For<IHostApplicationLifetime>();

        /// <summary>
        /// Сигнал обращения фонового сервиса к состоянию запуска хоста
        /// </summary>
        public TaskCompletionSource ApplicationStartedRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Управляемый источник времени
        /// </summary>
        public TrackingClock Clock { get; } = new();

        /// <summary>
        /// Состояние кода завершения
        /// </summary>
        public SyncExecutionState State { get; } = new();

        /// <summary>
        /// Абсолютный путь к корневому каталогу приложения
        /// </summary>
        public string ContentRoot { get; } = Path.GetFullPath(Path.GetTempPath());

        /// <summary>
        /// Количество созданных областей
        /// </summary>
        public int CreatedScopes => Volatile.Read(ref _createdScopes);

        /// <summary>
        /// Количество асинхронно освобождённых областей
        /// </summary>
        public int DisposedScopes => Volatile.Read(ref _disposedScopes);

        /// <summary>
        /// Настраивает фоновый сервис и подменённый обработчик команды
        /// </summary>
        public Fixture(bool once, Func<SyncStocksCommand, CancellationToken, Task<SyncRun>> execute, bool started = true)
        {
            if (started)
                _applicationStarted.Cancel();

            Lifetime.ApplicationStarted.Returns(_ =>
            {
                ApplicationStartedRead.TrySetResult();
                return _applicationStarted.Token;
            });

            Lifetime.ApplicationStopping.Returns(_applicationStopping.Token);
            Lifetime.When(lifetime => lifetime.StopApplication()).Do(_ => _applicationStopping.Cancel());

            var services = new ServiceCollection();
            services.AddScoped(_ =>
            {
                Interlocked.Increment(ref _createdScopes);
                return new ScopeProbe(() => Interlocked.Increment(ref _disposedScopes));
            });

            services.AddScoped<ISender>(provider =>
            {
                provider.GetRequiredService<ScopeProbe>();
                var sender = Substitute.For<ISender>();
                sender.Send(Arg.Any<SyncStocksCommand>(), Arg.Any<CancellationToken>())
                    .Returns(call =>
                    {
                        var command = call.Arg<SyncStocksCommand>();
                        Commands.Enqueue(command);
                        return execute(command, call.Arg<CancellationToken>());
                    });
                return sender;
            });

            _provider = services.BuildServiceProvider(validateScopes: true);
            var environment = Substitute.For<IHostEnvironment>();
            environment.ContentRootPath.Returns(ContentRoot);

            _worker = new SyncBackgroundService(
                _provider.GetRequiredService<IServiceScopeFactory>(),
                Options.Create(new SyncOptions
                {
                    FilePath = "exchange/stocks.csv",
                    IntervalSeconds = 60
                }),
                new SyncLaunchOptions { RunOnce = once },
                State, Lifetime, environment, Clock,
                NullLogger<SyncBackgroundService>.Instance);
        }

        /// <summary>
        /// Сигнализирует об успешном запуске тестового хоста
        /// </summary>
        public void SignalApplicationStarted() => _applicationStarted.Cancel();

        /// <summary>
        /// Запускает фоновый сервис
        /// </summary>
        public Task StartAsync() => _worker.StartAsync(CancellationToken.None);

        /// <summary>
        /// Ожидает завершения фонового сервиса с ограничением времени теста
        /// </summary>
        public Task WaitForCompletionAsync() => (_worker.ExecuteTask ?? throw new InvalidOperationException("Сервис не запущен")).WaitAsync(TestTimeout);

        /// <summary>
        /// Останавливает сервис и ожидает завершения его выполняемой задачи
        /// </summary>
        public async Task StopAsync()
        {
            using var timeout = new CancellationTokenSource(TestTimeout);
            await _worker.StopAsync(timeout.Token);
            await WaitForCompletionAsync();
        }

        /// <summary>
        /// Останавливает фоновую работу и освобождает контейнер, даже если проверка завершилась ошибкой
        /// </summary>
        public async ValueTask DisposeAsync()
        {
            try
            {
                if (_worker.ExecuteTask is not null)
                    await StopAsync();
            }
            finally
            {
                _worker.Dispose();
                await _provider.DisposeAsync();
                _applicationStopping.Dispose();
                _applicationStarted.Dispose();
            }
        }
    }
}