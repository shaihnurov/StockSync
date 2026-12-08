using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StockSync.Application.Common.Interfaces;
using StockSync.Persistence.Repositories;

namespace StockSync.Persistence.Extensions;

/// <summary>
/// Методы регистрации и инициализации слоя Persistence
/// </summary>
public static class PersistenceServiceExtensions
{
    /// <summary>
    /// Регистрирует фабрику контекстов SQLite и реализации репозиториев
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration, string contentRootPath)
    {
        var connectionString = GetConnectionString(configuration, contentRootPath);

        services.AddDbContextFactory<AppDbContext>(options => options.UseSqlite(connectionString));

        services.AddScoped<IProductMappingRepository, ProductMappingRepository>();
        services.AddScoped<ISyncRunRepository, SyncRunRepository>();
        services.AddScoped<ISyncFailureRepository, SyncFailureRepository>();

        return services;
    }

    /// <summary>
    /// Создаёт каталог базы данных и применяет имеющиеся миграции EF Core
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var factory = services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using var context = await factory.CreateDbContextAsync(cancellationToken);

        var connectionString = context.Database.GetConnectionString()
            ?? throw new InvalidOperationException("Не настроена строка подключения SQLite");

        var sqlite = new SqliteConnectionStringBuilder(connectionString);

        var directory = Path.GetDirectoryName(sqlite.DataSource)
            ?? throw new InvalidOperationException("Не удалось определить каталог базы данных");

        Directory.CreateDirectory(directory);
        await context.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>
    /// Проверяет строку подключения и формирует абсолютный путь к файлу SQLite
    /// </summary>
    private static string GetConnectionString(IConfiguration configuration, string contentRootPath)
    {
        var connectionString = configuration["Db:ConnectionString"];

        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Не настроена строка подключения Db:ConnectionString.");

        var sqlite = new SqliteConnectionStringBuilder(connectionString);

        if (string.IsNullOrWhiteSpace(sqlite.DataSource) ||
            string.Equals(sqlite.DataSource, ":memory:", StringComparison.OrdinalIgnoreCase) ||
            sqlite.DataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ||
            sqlite.Mode is SqliteOpenMode.Memory or SqliteOpenMode.ReadOnly)
        {
            throw new InvalidOperationException("Для StockSync необходимо записываемое файловое хранилище SQLite");
        }

        sqlite.DataSource = Path.GetFullPath(sqlite.DataSource, Path.GetFullPath(contentRootPath));
        sqlite.ForeignKeys = true;

        return sqlite.ToString();
    }
}