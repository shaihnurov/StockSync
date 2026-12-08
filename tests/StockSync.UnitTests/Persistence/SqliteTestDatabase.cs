using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StockSync.Persistence;

namespace StockSync.UnitTests.Persistence;

/// <summary>
/// Предоставляет изолированную базу в памяти для тестирования репозиториев
/// </summary>
internal sealed class SqliteTestDatabase : IDbContextFactory<AppDbContext>, IAsyncDisposable
{
    /// <summary>
    /// Открытое соединение, сохраняющее базу между экземплярами DbContext
    /// </summary>
    private readonly SqliteConnection _connection = new("Data Source=:memory:;Foreign Keys=True");

    /// <summary>
    /// Настройки контекстов, использующих тестовое соединение
    /// </summary>
    private readonly DbContextOptions<AppDbContext> _options;

    public SqliteTestDatabase() => _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;

    /// <summary>
    /// Открывает соединение и создаёт схему тестовой базы данных
    /// </summary>
    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();

        await using var context = CreateDbContext();
        await context.Database.EnsureCreatedAsync();
    }

    /// <summary>
    /// Создаёт отдельный контекст тестовой базы данных
    /// </summary>
    public AppDbContext CreateDbContext() => new AppDbContext(_options);

    /// <summary>
    /// Асинхронно создаёт отдельный контекст тестовой базы данных
    /// </summary>
    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateDbContext());
    }

    /// <summary>
    /// Закрывает соединение и освобождает тестовую базу данных
    /// </summary>
    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();
}