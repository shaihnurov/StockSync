using System.Globalization;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using StockSync.API.Contracts.Status;
using StockSync.Application.Common.Options;
using StockSync.Application.Features.Status;

namespace StockSync.API.Controllers.V1;

/// <summary>
/// Предоставляет информацию о состоянии синхронизации товарных остатков
/// </summary>
[ApiController]
[Route("api/status")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StatusController(ISender sender, IOptions<SyncOptions> options, TimeProvider clock) : ControllerBase
{
    /// <summary>
    /// Настройки синхронизации
    /// </summary>
    private readonly SyncOptions _options = options.Value;

    /// <summary>
    /// Возвращает состояние последнего прохода синхронизации
    /// </summary>
    [HttpGet]
    [ProducesResponseType<StatusResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<StatusResponse>> GetAsync(CancellationToken ct)
        => Ok(await ReadStatusAsync(ct));

    /// <summary>
    /// Проверяет результат последнего прохода синхронизации
    /// </summary>
    [HttpGet("/api/check")]
    [ProducesResponseType<StatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<StatusResponse>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<StatusResponse>> CheckAsync(CancellationToken ct)
    {
        var status = await ReadStatusAsync(ct);

        if (status.Success == true && status.FinishedAt is not null)
            return Ok(status);

        return StatusCode(StatusCodes.Status503ServiceUnavailable, status);
    }

    /// <summary>
    /// Получает состояние синхронизации через MediatR и преобразует его в контракт HTTP ответа
    /// </summary>
    private async Task<StatusResponse> ReadStatusAsync(CancellationToken ct)
    {
        var status = await sender.Send(new GetStatusQuery(), ct);

        var run = status.Run;

        bool? isFileStale = run?.FileModifiedAt is { } modifiedAt ? clock.GetUtcNow() - modifiedAt 
            > TimeSpan.FromMinutes(_options.StaleAfterMinutes) : null;

        return new StatusResponse
        {
            RunId = run?.Id,
            StartedAt = run?.StartedAt,
            FinishedAt = run?.FinishedAt,
            Mode = run?.Mode?.ToString(),
            Attempts = run?.Attempts ?? 0,
            UpdatedCount = run?.UpdatedCount ?? 0,
            FailedCount = run?.FailedCount ?? 0,
            Success = run?.Success,
            LastError = run?.LastError,
            FileModifiedAt = run?.FileModifiedAt,
            IsFileStale = isFileStale,
            StaleAfterMinutes = _options.StaleAfterMinutes,
            Failures = [.. status.Failures.Select(failure =>
                new StatusFailureResponse
                {
                    LineNumber = failure.LineNumber,
                    Barcode = failure.Barcode,
                    ChrtId = failure.ChrtId?.ToString(CultureInfo.InvariantCulture),
                    Reason = failure.Reason.ToString(),
                    Details = failure.Details,
                    HttpStatus = failure.HttpStatus,
                    RequestId = failure.RequestId
                })]
        };
    }
}