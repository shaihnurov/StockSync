using Microsoft.EntityFrameworkCore;
using StockSync.Domain.Entities;
using StockSync.Domain.Enums;
using StockSync.Persistence.Repositories;

namespace StockSync.UnitTests.Persistence;

/// <summary>
/// Проверяет сохранение, обновление и сортировку истории синхронизации
/// </summary>
public sealed class SyncRunRepositoryTests : IAsyncLifetime
{
    /// <summary>
    /// Изолированная база данных для каждого тестового сценария
    /// </summary>
    private readonly SqliteTestDatabase _database = new();

    /// <summary>
    /// Репозиторий истории проходов
    /// </summary>
    private SyncRunRepository Repository => new(_database);

    /// <summary>
    /// Подготавливает отдельную схему базы данных
    /// </summary>
    public Task InitializeAsync() => _database.InitializeAsync();

    /// <summary>
    /// Освобождает тестовую базу данных
    /// </summary>
    public async Task DisposeAsync() => await _database.DisposeAsync();

    /// <summary>
    /// Проверяет отсутствие истории при первом запуске приложения
    /// </summary>
    [Fact]
    public async Task GetLatestAsync_NoRuns_ReturnsNull()
        => Assert.Null(await Repository.GetLatestAsync(CancellationToken.None));

    /// <summary>
    /// Проверяет присвоение идентификатора и сохранение незавершённого прохода
    /// </summary>
    [Fact]
    public async Task AddAsync_NewRun_GeneratesIdAndPreservesNullState()
    {
        var run = new SyncRun { StartedAt = DateTimeOffset.UtcNow };

        var id = await Repository.AddAsync(run, CancellationToken.None);

        Assert.True(id > 0);
        Assert.Equal(id, run.Id);

        var saved = Assert.IsType<SyncRun>(await Repository.GetLatestAsync(CancellationToken.None));

        Assert.Equal(id, saved.Id);
        Assert.Equal(run.StartedAt, saved.StartedAt);
        Assert.Null(saved.Success);
        Assert.Null(saved.Mode);
        Assert.Null(saved.FinishedAt);
        Assert.Null(saved.FileModifiedAt);
    }

    /// <summary>
    /// Проверяет сохранение результата прохода с nullable-датами и режимом
    /// </summary>
    [Fact]
    public async Task UpdateAsync_CompletedRun_PersistsStatusAndDates()
    {
        var run = new SyncRun { StartedAt = DateTimeOffset.UtcNow };
        await Repository.AddAsync(run, CancellationToken.None);

        run.Attempts = 2;
        run.Mode = SyncMode.Normal;
        run.Success = false;
        run.UpdatedCount = 42;
        run.FailedCount = 3;
        run.FinishedAt = run.StartedAt.AddSeconds(10);
        run.FileModifiedAt = run.StartedAt.AddMinutes(-5);
        run.LastError = "Три позиции не были обновлены.";

        await Repository.UpdateAsync(run, CancellationToken.None);

        var saved = Assert.IsType<SyncRun>(await Repository.GetLatestAsync(CancellationToken.None));

        Assert.Equal(run.Id, saved.Id);
        Assert.Equal(2, saved.Attempts);
        Assert.Equal(SyncMode.Normal, saved.Mode);
        Assert.Equal(false, saved.Success);
        Assert.Equal(42, saved.UpdatedCount);
        Assert.Equal(3, saved.FailedCount);
        Assert.Equal(run.FinishedAt, saved.FinishedAt);
        Assert.Equal(run.FileModifiedAt, saved.FileModifiedAt);
        Assert.Equal(run.LastError, saved.LastError);
    }

    /// <summary>
    /// Проверяет выбор последнего прохода по абсолютному времени независимо от часового пояса
    /// </summary>
    [Fact]
    public async Task GetLatestAsync_DifferentOffsets_OrdersByUtcTime()
    {
        var latest = new SyncRun
        {
            StartedAt = new DateTimeOffset(2026, 12, 8, 11, 0, 0, TimeSpan.Zero)
        };
        var older = new SyncRun
        {
            StartedAt = new DateTimeOffset(2026, 12, 8, 15, 0, 0, TimeSpan.FromHours(5))
        };

        await Repository.AddAsync(latest, CancellationToken.None);
        await Repository.AddAsync(older, CancellationToken.None);

        var result = Assert.IsType<SyncRun>(await Repository.GetLatestAsync(CancellationToken.None));

        Assert.Equal(latest.Id, result.Id);
        Assert.Equal(TimeSpan.Zero, result.StartedAt.Offset);
    }

    /// <summary>
    /// Проверяет детерминированный выбор при одинаковом времени начала проходов
    /// </summary>
    [Fact]
    public async Task GetLatestAsync_EqualStartedAt_UsesIdAsTieBreaker()
    {
        var timestamp = DateTimeOffset.UtcNow;
        var first = new SyncRun { StartedAt = timestamp };
        var second = new SyncRun { StartedAt = timestamp };

        await Repository.AddAsync(first, CancellationToken.None);
        await Repository.AddAsync(second, CancellationToken.None);

        var saved = Assert.IsType<SyncRun>(await Repository.GetLatestAsync(CancellationToken.None));

        Assert.Equal(second.Id, saved.Id);
    }

    /// <summary>
    /// Проверяет отсутствие неявного добавления записи при обновлении неизвестного прохода
    /// </summary>
    [Fact]
    public async Task UpdateAsync_MissingRun_ThrowsConcurrencyException()
    {
        var run = new SyncRun { Id = 123, StartedAt = DateTimeOffset.UtcNow };

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => Repository.UpdateAsync(run, CancellationToken.None));

        Assert.Null(await Repository.GetLatestAsync(CancellationToken.None));
    }
}