namespace StockSync.Application.Common.Models.Wildberries;

/// <summary>
/// Результат выполнения операции API Wildberries
/// </summary>
public record WbResult
{
    /// <summary>
    /// Тип ошибки, возникшей при выполнении операции
    /// </summary>
    public required WbFailureKind FailureKind { get; init; }

    /// <summary>
    /// HTTP-код ответа API Wildberries
    /// </summary>
    public int? HttpStatusCode { get; init; }

    /// <summary>
    /// Рекомендуемая задержка перед повторной попыткой
    /// </summary>
    public TimeSpan? RetryAfter { get; init; }

    /// <summary>
    /// Коллекция ошибок, возникших при выполнении операции
    /// </summary>
    public IReadOnlyList<WbError> Errors { get; init; } = [];

    /// <summary>
    /// Определяет, была ли операция выполнена успешно
    /// </summary>
    public bool IsSuccess => FailureKind == WbFailureKind.None;
}