namespace StockSync.Application.Common.Models.Wildberries;

/// <summary>
/// Результат выполнения операции API Wildberries, одержащий возвращаемые данные
/// </summary>
public sealed record WbResult<T> : WbResult
{
    /// <summary>
    /// Данные, полученные в результате выполнения операции
    /// </summary>
    public T? Data { get; init; }
}