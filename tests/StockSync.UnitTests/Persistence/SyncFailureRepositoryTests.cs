using Microsoft.EntityFrameworkCore;
using StockSync.Domain.Entities;
using StockSync.Domain.Enums;
using StockSync.Persistence.Repositories;

namespace StockSync.UnitTests.Persistence;

/// <summary>
/// Проверяет хранение ошибок, транзакции и связи с проходами синхронизации
/// </summary>
public sealed class SyncFailureRepositoryTests : IAsyncLifetime
{
    /// <summary>
    /// Изолированная база данных для каждого тестового сценария
    /// </summary>
    private readonly SqliteTestDatabase _database = new();

    /// <summary>
    /// Репозиторий ошибок проходов синхронизации
    /// </summary>
    private SyncFailureRepository Repository => new(_database);

    /// <summary>
    /// Репозиторий проходов синхронизации
    /// </summary>
    private SyncRunRepository Runs => new(_database);

    /// <summary>
    /// Подготавливает отдельную схему базы данных
    /// </summary>
    public Task InitializeAsync() => _database.InitializeAsync();

    /// <summary>
    /// Освобождает тестовую базу данных
    /// </summary>
    public async Task DisposeAsync() => await _database.DisposeAsync();

    /// <summary>
    /// Проверяет сохранение всех полей ошибки без потери точности идентификатора
    /// </summary>
    [Fact]
    public async Task ReplaceForRunAsync_ValidFailure_PersistsAllFields()
    {
        var runId = await CreateRunAsync();
        var failure = new SyncFailure
        {
            SyncRunId = runId,
            LineNumber = 12,
            Barcode = "000123",
            ChrtId = ulong.MaxValue,
            Reason = FailureReason.WildberriesApiError,
            Details = "Ошибка API",
            HttpStatus = 409,
            RequestId = "request-123"
        };

        await Repository.ReplaceForRunAsync(runId, [failure], CancellationToken.None);

        var saved = Assert.Single(await Repository.GetByRunIdAsync(runId, CancellationToken.None));

        Assert.True(saved.Id > 0);
        Assert.Equal(runId, saved.SyncRunId);
        Assert.Equal(failure.LineNumber, saved.LineNumber);
        Assert.Equal(failure.Barcode, saved.Barcode);
        Assert.Equal(failure.ChrtId, saved.ChrtId);
        Assert.Equal(failure.Reason, saved.Reason);
        Assert.Equal(failure.Details, saved.Details);
        Assert.Equal(failure.HttpStatus, saved.HttpStatus);
        Assert.Equal(failure.RequestId, saved.RequestId);
    }

    /// <summary>
    /// Проверяет сохранение ошибки без идентификатора товара и HTTP-ответа
    /// </summary>
    [Fact]
    public async Task ReplaceForRunAsync_NullOptionalFields_PreservesNulls()
    {
        var runId = await CreateRunAsync();

        await Repository.ReplaceForRunAsync(runId, [new SyncFailure { Reason = FailureReason.InvalidRowFormat, Details = "Ошибка формата" }],
            CancellationToken.None);

        var saved = Assert.Single(await Repository.GetByRunIdAsync(runId, CancellationToken.None));

        Assert.Equal(runId, saved.SyncRunId);
        Assert.Null(saved.ChrtId);
        Assert.Null(saved.Barcode);
        Assert.Null(saved.LineNumber);
        Assert.Null(saved.HttpStatus);
        Assert.Null(saved.RequestId);
    }

    /// <summary>
    /// Проверяет замену ошибок только указанного прохода
    /// </summary>
    [Fact]
    public async Task ReplaceForRunAsync_NewFailures_DoesNotAffectOtherRuns()
    {
        var firstRun = await CreateRunAsync();
        var secondRun = await CreateRunAsync();

        await Repository.ReplaceForRunAsync(firstRun, [CreateFailure("111")], CancellationToken.None);
        await Repository.ReplaceForRunAsync(secondRun, [CreateFailure("222")], CancellationToken.None);

        await Repository.ReplaceForRunAsync(firstRun, [CreateFailure("333")], CancellationToken.None);

        var firstFailure = Assert.Single(await Repository.GetByRunIdAsync(firstRun, CancellationToken.None));
        var secondFailure = Assert.Single(await Repository.GetByRunIdAsync(secondRun, CancellationToken.None));

        Assert.Equal("333", firstFailure.Barcode);
        Assert.Equal("222", secondFailure.Barcode);
    }

    /// <summary>
    /// Проверяет удаление устаревших ошибок при успешной повторной попытке
    /// </summary>
    [Fact]
    public async Task ReplaceForRunAsync_EmptyList_RemovesPreviousFailures()
    {
        var runId = await CreateRunAsync();
        await Repository.ReplaceForRunAsync(runId, [CreateFailure("111")], CancellationToken.None);
        await Repository.ReplaceForRunAsync(runId, [], CancellationToken.None);

        Assert.Empty(await Repository.GetByRunIdAsync(runId, CancellationToken.None));
    }

    /// <summary>
    /// Проверяет откат удаления старых ошибок при нарушении ограничения NOT NULL
    /// </summary>
    [Fact]
    public async Task ReplaceForRunAsync_InsertFails_RollsBackReplacement()
    {
        var runId = await CreateRunAsync();
        await Repository.ReplaceForRunAsync(runId, [CreateFailure("111")], CancellationToken.None);

        var invalid = CreateFailure("222");
        invalid.Details = null!;

        await Assert.ThrowsAsync<DbUpdateException>(() => Repository.ReplaceForRunAsync(runId, [invalid], CancellationToken.None));

        var saved = Assert.Single(await Repository.GetByRunIdAsync(runId, CancellationToken.None));

        Assert.Equal("111", saved.Barcode);
    }

    /// <summary>
    /// Проверяет отказ от сохранения ошибок для несуществующего прохода
    /// </summary>
    [Fact]
    public async Task ReplaceForRunAsync_MissingRun_ThrowsInvalidOperation()
        => await Assert.ThrowsAsync<InvalidOperationException>(() => Repository.ReplaceForRunAsync(123, [CreateFailure("111")], CancellationToken.None));

    /// <summary>
    /// Проверяет запрет переноса ошибки другого прохода в текущий проход
    /// </summary>
    [Fact]
    public async Task ReplaceForRunAsync_FailureFromAnotherRun_ThrowsArgumentException()
    {
        var firstRun = await CreateRunAsync();
        var secondRun = await CreateRunAsync();

        var failure = CreateFailure("111");
        failure.SyncRunId = secondRun;

        await Assert.ThrowsAsync<ArgumentException>(() => Repository.ReplaceForRunAsync(firstRun, [failure], CancellationToken.None));

        Assert.Empty(await Repository.GetByRunIdAsync(firstRun, CancellationToken.None));
    }

    /// <summary>
    /// Проверяет ограничение внешнего ключа непосредственно в SQLite
    /// </summary>
    [Fact]
    public async Task Database_FailureWithoutRun_EnforcesForeignKey()
    {
        await using var context = _database.CreateDbContext();

        var failure = CreateFailure("111");
        failure.SyncRunId = 123;

        context.SyncFailures.Add(failure);

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    /// <summary>
    /// Проверяет каскадное удаление ошибок при удалении прохода
    /// </summary>
    [Fact]
    public async Task Database_DeleteRun_CascadesFailures()
    {
        var runId = await CreateRunAsync();
        await Repository.ReplaceForRunAsync(runId, [CreateFailure("111")], CancellationToken.None);

        await using (var context = _database.CreateDbContext())
            await context.SyncRuns.Where(run => run.Id == runId).ExecuteDeleteAsync();

        Assert.Empty(await Repository.GetByRunIdAsync(runId, CancellationToken.None));
    }

    /// <summary>
    /// Создаёт тестовый проход синхронизации
    /// </summary>
    private Task<long> CreateRunAsync() =>
        Runs.AddAsync(new SyncRun { StartedAt = DateTimeOffset.UtcNow }, CancellationToken.None);

    /// <summary>
    /// Создаёт тестовую ошибку для указанного штрихкода
    /// </summary>
    private static SyncFailure CreateFailure(string barcode) =>
        new()
        {
            Barcode = barcode,
            Reason = FailureReason.InvalidAmount,
            Details = "Некорректный остаток"
        };
}