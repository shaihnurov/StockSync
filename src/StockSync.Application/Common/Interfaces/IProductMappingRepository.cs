using StockSync.Domain.Entities;

namespace StockSync.Application.Common.Interfaces;

/// <summary>
/// Предоставляет методы работы с сохранёнными сопоставлениями товарных штрихкодов
/// </summary>
public interface IProductMappingRepository
{
    /// <summary>
    /// Асинхронно получает все сохранённые сопоставления товаров
    /// </summary>
    Task<IReadOnlyList<ProductMapping>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Асинхронно заменяет существующие сопоставления новым полным набором в рамках одной транзакции
    /// </summary>
    Task ReplaceAllAsync(IReadOnlyCollection<ProductMapping> mappings, CancellationToken cancellationToken);
}