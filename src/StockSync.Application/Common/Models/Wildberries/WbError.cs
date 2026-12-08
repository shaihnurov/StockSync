namespace StockSync.Application.Common.Models.Wildberries;

/// <summary>
/// Информация об ошибке API Wildberries
/// </summary>
public sealed record WbError
{
    /// <summary>
    /// Код ошибки API Wildberries
    /// </summary>
    public string? Code { get; init; }

    /// <summary>
    /// Описание ошибки
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// Идентификатор запроса API Wildberries
    /// </summary>
    public string? RequestId { get; init; }

    /// <summary>
    /// Коллекция товарных позиций, при обработке которых возникла ошибка
    /// </summary>
    public IReadOnlyList<WbErrorItem> Items { get; init; } = [];
}