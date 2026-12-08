using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StockSync.Application.Common.Interfaces;
using StockSync.Application.Common.Models.Wildberries;
using StockSync.Application.Features.Mapping;
using StockSync.Application.Features.Status;
using StockSync.Domain.Entities;
using Xunit;

namespace StockSync.UnitTests.Application;

/// <summary>
/// Проверяет обновление полного снимка сопоставлений и получение статуса
/// </summary>
public sealed class MappingAndStatusTests
{
    /// <summary>
    /// Проверяет исключение неоднозначного баркода и объединение одинаковых сопоставлений
    /// </summary>
    [Fact]
    public async Task Refresh_StoresOnlyUnambiguousMappings()
    {
        var client = Substitute.For<IWbContentClient>();
        var repository = Substitute.For<IProductMappingRepository>();
        client.GetProductMappingsAsync(Arg.Any<CancellationToken>()).Returns(
            new WbResult<IReadOnlyList<ProductSizeMapping>>
            {
                FailureKind = WbFailureKind.None,
                Data =
                [
                    new ProductSizeMapping { ChrtId = 1, Barcodes = ["001", "001", "002"] },
                    new ProductSizeMapping { ChrtId = 2, Barcodes = ["002", "003"] }
                ]
            });

        var handler = new RefreshMappingCommandHandler(client, repository, TimeProvider.System, NullLogger<RefreshMappingCommandHandler>.Instance);
        var result = await handler.Handle(new RefreshMappingCommand(), CancellationToken.None);

        Assert.True(result.Response.IsSuccess);
        Assert.Equal(2, result.MappingCount);
        Assert.Equal("002", Assert.Single(result.AmbiguousBarcodes));
        await repository.Received(1).ReplaceAllAsync(
            Arg.Is<IReadOnlyCollection<ProductMapping>>(mappings =>
                mappings.Count == 2 &&
                mappings.Any(mapping => mapping.Barcode == "001" && mapping.ChrtId == 1) &&
                mappings.Any(mapping => mapping.Barcode == "003" && mapping.ChrtId == 2)),
            Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет сохранение предыдущего снимка при ошибке запроса каталога
    /// </summary>
    [Fact]
    public async Task Refresh_DoesNotOverwriteCacheOnFailure()
    {
        var client = Substitute.For<IWbContentClient>();
        var repository = Substitute.For<IProductMappingRepository>();
        client.GetProductMappingsAsync(Arg.Any<CancellationToken>()).Returns(new WbResult<IReadOnlyList<ProductSizeMapping>> { FailureKind = WbFailureKind.Network });

        var handler = new RefreshMappingCommandHandler(client, repository, TimeProvider.System, NullLogger<RefreshMappingCommandHandler>.Instance);
        var result = await handler.Handle(new RefreshMappingCommand(), CancellationToken.None);

        Assert.False(result.Response.IsSuccess);
        await repository.DidNotReceive().ReplaceAllAsync(Arg.Any<IReadOnlyCollection<ProductMapping>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет получение пустого статуса до первого запуска
    /// </summary>
    [Fact]
    public async Task Status_ReturnsEmptyBeforeFirstRun()
    {
        var runs = Substitute.For<ISyncRunRepository>();
        var failures = Substitute.For<ISyncFailureRepository>();
        runs.GetLatestAsync(Arg.Any<CancellationToken>()).Returns((SyncRun?)null);

        var result = await new GetStatusQueryHandler(runs, failures).Handle(new GetStatusQuery(), CancellationToken.None);

        Assert.Null(result.Run);
        Assert.Empty(result.Failures);
        await failures.DidNotReceive().GetByRunIdAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Проверяет получение актуальных ошибок последнего прохода
    /// </summary>
    [Fact]
    public async Task Status_ReturnsLatestRunAndFailures()
    {
        var runs = Substitute.For<ISyncRunRepository>();
        var failures = Substitute.For<ISyncFailureRepository>();
        var run = new SyncRun { Id = 13 };
        var failure = new SyncFailure { SyncRunId = 13, Barcode = "001" };
        runs.GetLatestAsync(Arg.Any<CancellationToken>()).Returns(run);
        failures.GetByRunIdAsync(13, Arg.Any<CancellationToken>()).Returns([failure]);

        var result = await new GetStatusQueryHandler(runs, failures).Handle(new GetStatusQuery(), CancellationToken.None);

        Assert.Same(run, result.Run);
        Assert.Same(failure, Assert.Single(result.Failures));
    }
}