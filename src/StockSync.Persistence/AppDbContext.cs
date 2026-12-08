using Microsoft.EntityFrameworkCore;
using StockSync.Domain.Entities;

namespace StockSync.Persistence;

/// <summary>
/// Контекст бд
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    /// <summary>
    /// Сопоставления штрихкодов и идентификаторов размеров товаров Wildberries
    /// </summary>
    public DbSet<ProductMapping> ProductMappings => Set<ProductMapping>();

    /// <summary>
    /// История проходов синхронизации товарных остатков
    /// </summary>
    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();

    /// <summary>
    /// Ошибки отдельных проходов синхронизации
    /// </summary>
    public DbSet<SyncFailure> SyncFailures => Set<SyncFailure>();

    /// <summary>
    /// Применяет конфигурации сущностей
    /// </summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}