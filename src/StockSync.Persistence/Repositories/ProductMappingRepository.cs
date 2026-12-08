using Microsoft.EntityFrameworkCore;
using StockSync.Application.Common.Interfaces;
using StockSync.Domain.Entities;

namespace StockSync.Persistence.Repositories;

/// <summary>
/// Выполняет операции хранения сопоставлений товарных штрихкодов
/// </summary>
public sealed class ProductMappingRepository(IDbContextFactory<AppDbContext> contextFactory) : IProductMappingRepository
{
    /// <summary>
    /// Фабрика независимых контекстов бд
    /// </summary>
    private readonly IDbContextFactory<AppDbContext> _contextFactory = contextFactory;

    /// <summary>
    /// Получает все сохранённые сопоставления без трекинга
    /// </summary>
    public async Task<IReadOnlyList<ProductMapping>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.ProductMappings.AsNoTracking().OrderBy(mapping => mapping.Barcode).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Атомарно заменяет существующий набор сопоставлений новым полным снимком
    /// </summary>
    public async Task ReplaceAllAsync(IReadOnlyCollection<ProductMapping> mappings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mappings);

        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        await context.ProductMappings.ExecuteDeleteAsync(ct);

        if (mappings.Count > 0)
        {
            context.ProductMappings.AddRange(mappings);
            await context.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }
}