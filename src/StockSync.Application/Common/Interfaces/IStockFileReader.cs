using StockSync.Domain.Models;

namespace StockSync.Application.Common.Interfaces;

/// <summary>
/// Предоставляет методы чтения файлов товарных остатков
/// </summary>
public interface IStockFileReader
{
    /// <summary>
    /// Асинхронно считывает и разбирает файл товарных остатков
    /// </summary>
    Task<ParseResult> ReadAsync(string filePath, CancellationToken cancellationToken);
}