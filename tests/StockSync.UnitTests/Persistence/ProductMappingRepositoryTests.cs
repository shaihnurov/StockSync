using StockSync.Domain.Entities;
using StockSync.Persistence.Repositories;

namespace StockSync.UnitTests.Persistence;

/// <summary>
/// Проверяет хранение и атомарное обновление сопоставлений товаров
/// </summary>
public sealed class ProductMappingRepositoryTests : IAsyncLifetime
{
    /// <summary>
    /// Изолированная бд для каждого тестового сценария
    /// </summary>
    private readonly SqliteTestDatabase _database = new();

    /// <summary>
    /// Репозиторий сопоставлений товаров
    /// </summary>
    private ProductMappingRepository Repository => new(_database);

    /// <summary>
    /// Подготавливает отдельную схему базы данных
    /// </summary>
    public Task InitializeAsync() => _database.InitializeAsync();

    /// <summary>
    /// Освобождает тестовую базу данных
    /// </summary>
    public async Task DisposeAsync() => await _database.DisposeAsync();

    /// <summary>
    /// Проверяет сохранение полного диапазона идентификаторов и ведущих нулей штрихкода
    /// </summary>
    [Fact]
    public async Task ReplaceAllAsync_FullUInt64Range_PreservesIdentifiersAndUtcDate()
    {
        var timestamp = new DateTimeOffset(2026, 12, 8, 15, 30, 0, TimeSpan.FromHours(5)).AddTicks(1234);

        await Repository.ReplaceAllAsync([CreateMapping("000123", ulong.MaxValue, timestamp)], CancellationToken.None);

        var mapping = Assert.Single(await Repository.GetAllAsync(CancellationToken.None));

        Assert.Equal("000123", mapping.Barcode);
        Assert.Equal(ulong.MaxValue, mapping.ChrtId);
        Assert.Equal(timestamp.ToUniversalTime(), mapping.UpdatedAt);
        Assert.Equal(TimeSpan.Zero, mapping.UpdatedAt.Offset);
        Assert.Equal(timestamp.UtcTicks, mapping.UpdatedAt.UtcTicks);
    }

    /// <summary>
    /// Проверяет полную замену устаревших сопоставлений актуальными данными
    /// </summary>
    [Fact]
    public async Task ReplaceAllAsync_NewSnapshot_ReplacesOldMappings()
    {
        await Repository.ReplaceAllAsync([CreateMapping("111", 1), CreateMapping("222", 2)], CancellationToken.None);
        await Repository.ReplaceAllAsync([CreateMapping("111", 9), CreateMapping("333", 3)], CancellationToken.None);

        var mappings = await Repository.GetAllAsync(CancellationToken.None);

        Assert.Collection(mappings,
            first =>
            {
                Assert.Equal("111", first.Barcode);
                Assert.Equal(9UL, first.ChrtId);
            },
            second => Assert.Equal("333", second.Barcode));
    }

    /// <summary>
    /// Проверяет допустимость нескольких штрихкодов для одного размера товара
    /// </summary>
    [Fact]
    public async Task ReplaceAllAsync_SameChrtIdWithDifferentBarcodes_PreservesBoth()
    {
        await Repository.ReplaceAllAsync([CreateMapping("111", 1), CreateMapping("222", 1)], CancellationToken.None);

        var mappings = await Repository.GetAllAsync(CancellationToken.None);

        Assert.Equal(2, mappings.Count);
        Assert.All(mappings, mapping => Assert.Equal(1UL, mapping.ChrtId));
    }

    /// <summary>
    /// Проверяет сохранение старого снимка при ошибке замены сопоставлений
    /// </summary>
    [Fact]
    public async Task ReplaceAllAsync_DuplicateBarcode_RollsBackReplacement()
    {
        await Repository.ReplaceAllAsync([CreateMapping("111", 1)], CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Repository.ReplaceAllAsync([CreateMapping("222", 2), CreateMapping("222", 3)], CancellationToken.None));

        var mapping = Assert.Single(await Repository.GetAllAsync(CancellationToken.None));

        Assert.Equal("111", mapping.Barcode);
        Assert.Equal(1UL, mapping.ChrtId);
    }

    /// <summary>
    /// Проверяет замену предыдущего снимка подтверждённым пустым набором
    /// </summary>
    [Fact]
    public async Task ReplaceAllAsync_EmptySnapshot_ClearsMappings()
    {
        await Repository.ReplaceAllAsync([CreateMapping("111", 1)], CancellationToken.None);
        await Repository.ReplaceAllAsync([], CancellationToken.None);

        Assert.Empty(await Repository.GetAllAsync(CancellationToken.None));
    }

    /// <summary>
    /// Создаёт тестовое сопоставление со значениями по умолчанию
    /// </summary>
    private static ProductMapping CreateMapping(string barcode, ulong chrtId, DateTimeOffset? updatedAt = null) => 
        new()
        {
            Barcode = barcode,
            ChrtId = chrtId,
            UpdatedAt = updatedAt ?? DateTimeOffset.UtcNow
        };
}