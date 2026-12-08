using MediatR;
using StockSync.Domain.Entities;

namespace StockSync.Application.Features.Stocks;

/// <summary>
/// Запускает один логический проход синхронизации остатков с возможными повторами
/// </summary>
public sealed record SyncStocksCommand : IRequest<SyncRun>
{
    /// <summary>
    /// Путь к CSV-файлу; отсутствующий файл допускается для режима Fallback
    /// </summary>
    public required string FilePath { get; init; }

    /// <summary>
    /// Ограничивает число попыток и длительность прохода для режима --once
    /// </summary>
    public bool RunOnce { get; init; }
}