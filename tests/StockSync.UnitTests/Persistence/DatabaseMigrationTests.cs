using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StockSync.Domain.Entities;
using StockSync.Persistence;

namespace StockSync.UnitTests.Persistence;

/// <summary>
/// Проверяет применение миграций
/// </summary>
public sealed class DatabaseMigrationTests
{
    /// <summary>
    /// Проверяет создание схемы миграциями и чтение сохранённых данных после повторного открытия файла
    /// </summary>
    [Fact]
    public async Task MigrateAsync_NewFile_PersistsMappingsAfterReopen()
    {
        var directory = Path.Combine(Path.GetTempPath(), "StockSync", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory, "stocksync.db"),
                ForeignKeys = true,
                Pooling = false
            }.ToString();

            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options;

            await using (var context = new AppDbContext(options))
            {
                Assert.NotEmpty(context.Database.GetMigrations());

                await context.Database.MigrateAsync();

                Assert.NotEmpty(await context.Database.GetAppliedMigrationsAsync());
                Assert.Empty(await context.Database.GetPendingMigrationsAsync());

                context.ProductMappings.Add(new ProductMapping
                {
                    Barcode = "000123",
                    ChrtId = ulong.MaxValue,
                    UpdatedAt = DateTimeOffset.UtcNow
                });

                await context.SaveChangesAsync();
            }

            await using (var context = new AppDbContext(options))
            {
                var mapping = await context.ProductMappings.AsNoTracking().SingleAsync();

                Assert.Equal("000123", mapping.Barcode);
                Assert.Equal(ulong.MaxValue, mapping.ChrtId);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}