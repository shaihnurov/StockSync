using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using StockSync.API.Extensions;
using StockSync.Application.Features.Status;
using StockSync.Infrastructure.Hosting;
using StockSync.Persistence.Extensions;
using StockSync.UnitTests.Wildberries;

namespace StockSync.UnitTests.Integration;

/// <summary>
/// Создаёт изолированное окружение для сквозного тестирования синхронизации
/// </summary>
internal sealed class SyncIntegrationFixture : IDisposable
{
    /// <summary>
    /// Временный каталог тестового окружения
    /// </summary>
    private readonly string _directory;

    /// <summary>
    /// Путь к тестовой базе
    /// </summary>
    private readonly string _databasePath;

    /// <summary>
    /// Путь к файлу товарных остатков
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    /// Эмулируемый сервер Wildberries
    /// </summary>
    public FakeWbServer Api { get; } = new();

    /// <summary>
    /// Создаёт временный каталог для тестового окружения
    /// </summary>
    public SyncIntegrationFixture()
    {
        _directory = Path.Combine(Path.GetTempPath(), "StockSync", "Integration", Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(_directory);

        FilePath = Path.Combine(_directory, "stocks.csv");

        _databasePath = Path.Combine(_directory, "stocksync.db");
    }

    /// <summary>
    /// Записывает тестовую выгрузку товарных остатков
    /// </summary>
    public Task WriteCsvAsync(string content) => File.WriteAllTextAsync(FilePath, "баркод;остаток\n" + content);

    /// <summary>
    /// Запускает настоящий хост в режиме однократной синхронизации и возвращает сохранённый результат
    /// </summary>
    public async Task<(SyncExitCode ExitCode, SyncStatus Status)> RunAsync(int maxAttempts = 2, int batchSize = 2)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
            ContentRootPath = _directory,
            EnvironmentName = "Testing"
        });

        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Wb:ContentBaseUrl"] = "https://content.example.invalid",
                ["Wb:MarketplaceBaseUrl"] = "https://marketplace.example.invalid",
                ["Wb:CommonBaseUrl"] = "https://common.example.invalid",

                ["Wb:MarketplaceToken"] = FakeWbServer.Token,
                ["Wb:ContentToken"] = FakeWbServer.Token,
                ["Wb:WarehouseId"] = FakeWbServer.WarehouseId.ToString(),

                ["Wb:UseProxy"] = "false",
                ["Wb:MaxRequestsPerSecond"] = "1",
                ["Wb:MinRequestIntervalMilliseconds"] = "1500",

                ["Sync:FilePath"] = FilePath,
                ["Sync:IntervalSeconds"] = "60",
                ["Sync:StaleAfterMinutes"] = "60",
                ["Sync:BatchSize"] = batchSize.ToString(),
                ["Sync:MaxParallelism"] = "2",
                ["Sync:RetryMaxDelaySeconds"] = "2",
                ["Sync:VerifyAfterWrite"] = "true",
                ["Sync:MappingRefreshMinutes"] = "60",
                ["Sync:OnceMaxAttempts"] = maxAttempts.ToString(),
                ["Sync:OnceTimeoutSeconds"] = "45",

                ["Db:ConnectionString"] = $"Data Source={_databasePath};Pooling=False"
            });

        builder.AddStockSync(runOnce: true);

        builder.Services.ConfigureAll<HttpClientFactoryOptions>(options =>
        {
            options.HttpMessageHandlerBuilderActions.Add(handlerBuilder =>
            {
                handlerBuilder.PrimaryHandler =new StubHttpMessageHandler(Api.HandleAsync);
            });
        });

        using var host = builder.Build();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        await host.Services.InitializeDatabaseAsync(timeout.Token);

        var executionState = host.Services.GetRequiredService<SyncExecutionState>();

        await host.StartAsync(timeout.Token);

        await host.WaitForShutdownAsync(timeout.Token).WaitAsync(timeout.Token);

        await using var scope = host.Services.CreateAsyncScope();

        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var status = await sender.Send(new GetStatusQuery(), timeout.Token);

        return (executionState.ExitCode, status);
    }

    /// <summary>
    /// Удаляет временные файлы и тестовую базу данных
    /// </summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}