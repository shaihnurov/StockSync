using Serilog;
using StockSync.API.Extensions;
using StockSync.API.Startup;
using StockSync.Persistence.Extensions;
using StockSync.Infrastructure.Hosting;

var launch = SyncLaunchArguments.Parse(args);

if (launch.RunOnce)
    return await RunOnceAsync(launch.ConfigurationArguments);

var builder = WebApplication.CreateBuilder(launch.ConfigurationArguments);

builder.AddStockSync(runOnce: false);
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

await app.Services.InitializeDatabaseAsync();

app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthorization();

app.MapControllers();

await app.RunAsync();

return (int)SyncExitCode.Success;

/// <summary>
/// Запускает синхронизацию в Generic Host без HTTP-сервера и возвращает код завершения процесса
/// </summary>
static async Task<int> RunOnceAsync(string[] configurationArguments)
{
    try
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = configurationArguments,
            EnvironmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
        });

        builder.AddStockSync(runOnce: true);

        using var host = builder.Build();
        await host.Services.InitializeDatabaseAsync();

        var executionState = host.Services.GetRequiredService<SyncExecutionState>();

        await host.StartAsync();
        await host.WaitForShutdownAsync();

        return (int)executionState.ExitCode;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"Ошибка режима --once: {exception.GetType().Name}.");
        return (int)SyncExitCode.Failed;
    }
}