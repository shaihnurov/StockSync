using System.Text;
using StockSync.Domain.Enums;
using StockSync.Domain.Models;
using StockSync.Infrastructure.Files;

namespace StockSync.UnitTests.Files;

/// <summary>
/// Проверяет чтение и разбор CSV-файлов товарных остатков
/// </summary>
public sealed class CsvStockFileReaderTests : IDisposable
{
    /// <summary>
    /// Экземпляр тестируемого парсера
    /// </summary>
    private readonly CsvStockFileReader _reader = new();

    /// <summary>
    /// Временный каталог для тестовых файлов
    /// </summary>
    private readonly string _directory;

    /// <summary>
    /// Путь к тестовому файлу товарных остатков
    /// </summary>
    private readonly string _filePath;

    /// <summary>
    /// Создаёт изолированный временный каталог для тестового сценария
    /// </summary>
    public CsvStockFileReaderTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "StockSync", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _filePath = Path.Combine(_directory, "stocks.csv");
    }

    /// <summary>
    /// Проверяет чтение предоставленного примера файла
    /// </summary>
    [Fact]
    public async Task ReadAsync_RealExample_ReturnsStockRow()
    {
        var result = await ReadFileAsync("баркод;остаток\n2086666057341;138");

        Assert.True(result.IsSuccess);
        var row = Assert.Single(result.Rows);
        Assert.Equal("2086666057341", row.Barcode);
        Assert.Equal(138, row.Amount);
        Assert.Equal(2, row.LineNumber);
        Assert.Equal(new DateTimeOffset(File.GetLastWriteTimeUtc(_filePath)), result.FileModifiedAt);
        Assert.Empty(result.Failures);
        Assert.Empty(result.Warnings);
    }

    /// <summary>
    /// Проверяет поддерживаемые кодировки и варианты окончания строк
    /// </summary>
    [Theory]
    [InlineData("utf8", "\n")]
    [InlineData("utf8-bom", "\r\n")]
    [InlineData("cp1251", "\r\n")]
    public async Task ReadAsync_SupportedEncoding_ReturnsRows(string encodingName, string newline)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        var encoding = encodingName switch
        {
            "utf8-bom" => new UTF8Encoding(true),
            "cp1251" => Encoding.GetEncoding(1251),
            _ => new UTF8Encoding(false)
        };

        var result = await ReadFileAsync($" БАРКОД ; Остаток {newline} 000123 ; 138 {newline}", encoding);

        Assert.True(result.IsSuccess);
        var row = Assert.Single(result.Rows);
        Assert.Equal("000123", row.Barcode);
        Assert.Equal(138, row.Amount);
        Assert.Empty(result.Failures);
    }

    /// <summary>
    /// Проверяет поддержку прежнего английского заголовка
    /// </summary>
    [Fact]
    public async Task ReadAsync_EnglishHeader_ReturnsRows()
    {
        var result = await ReadFileAsync("barcode;balance\n123;42");

        Assert.True(result.IsSuccess);
        Assert.Equal("123", Assert.Single(result.Rows).Barcode);
    }

    /// <summary>
    /// Проверяет сохранение исходных допустимых значений остатков
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(100000)]
    public async Task ReadAsync_ValidBoundaryAmount_PreservesAmount(int amount)
    {
        var result = await ReadFileAsync($"баркод;остаток\n123;{amount}");

        Assert.True(result.IsSuccess);
        Assert.Equal(amount, Assert.Single(result.Rows).Amount);
    }

    /// <summary>
    /// Проверяет классификацию ошибок отдельных строк
    /// </summary>
    [Theory]
    [InlineData(";138", FailureReason.InvalidBarcode)]
    [InlineData("2,08667E+12;138", FailureReason.InvalidBarcode)]
    [InlineData("abc;138", FailureReason.InvalidBarcode)]
    [InlineData("123;", FailureReason.InvalidAmount)]
    [InlineData("123;н/д", FailureReason.InvalidAmount)]
    [InlineData("123;2.5", FailureReason.InvalidAmount)]
    [InlineData("123;-1", FailureReason.NegativeAmount)]
    [InlineData("123;100001", FailureReason.AmountLimitExceeded)]
    [InlineData("123;138;12", FailureReason.InvalidRowFormat)]
    [InlineData("123", FailureReason.InvalidRowFormat)]
    public async Task ReadAsync_InvalidRow_ReturnsFailure(string line, FailureReason reason)
    {
        var result = await ReadFileAsync($"баркод;остаток\n{line}\n456;42");

        Assert.True(result.IsSuccess);
        Assert.Equal("456", Assert.Single(result.Rows).Barcode);

        var failure = Assert.Single(result.Failures);
        Assert.Equal(2, failure.LineNumber);
        Assert.Equal(reason, failure.Reason);
    }

    /// <summary>
    /// Проверяет исключение всех идентичных дубликатов
    /// </summary>
    [Fact]
    public async Task ReadAsync_IdenticalDuplicates_ExcludesAllRows()
    {
        var result = await ReadFileAsync("баркод;остаток\n123;115\n123;115\n456;42");

        Assert.True(result.IsSuccess);
        Assert.Equal("456", Assert.Single(result.Rows).Barcode);

        Assert.Equal(2, result.Failures.Count);

        Assert.Equal([2, 3], result.Failures.Select(failure => failure.LineNumber));

        Assert.All(result.Failures, failure =>
        {
            Assert.Equal("123", failure.Barcode);
            Assert.Equal(FailureReason.DuplicateBarcode, failure.Reason);
        });

        Assert.Empty(result.Warnings);
    }

    /// <summary>
    /// Проверяет исключение дубликатов, даже если одна из строк содержит некорректный остаток
    /// </summary>
    [Theory]
    [InlineData("123;н/д", FailureReason.InvalidAmount)]
    [InlineData("123;-1", FailureReason.NegativeAmount)]
    [InlineData("123;100001", FailureReason.AmountLimitExceeded)]
    [InlineData("123;100;200", FailureReason.InvalidRowFormat)]
    public async Task ReadAsync_DuplicateWithInvalidRow_ExcludesAllOccurrences(string invalidRow, FailureReason expectedReason)
    {
        var result = await ReadFileAsync($"баркод;остаток\n123;115\n{invalidRow}\n456;42");

        Assert.True(result.IsSuccess);
        Assert.Equal("456", Assert.Single(result.Rows).Barcode);
        Assert.Equal(2, result.Failures.Count);

        Assert.Equal(FailureReason.DuplicateBarcode, result.Failures[0].Reason);

        Assert.Equal(expectedReason, result.Failures[1].Reason);

        Assert.All(result.Failures, failure => Assert.Equal("123", failure.Barcode));

        Assert.Empty(result.Warnings);
    }

    /// <summary>
    /// Проверяет исключение всех вхождений штрихкода, который встречается более двух раз
    /// </summary>
    [Fact]
    public async Task ReadAsync_TripleDuplicate_ExcludesAllOccurrences()
    {
        var result = await ReadFileAsync("баркод;остаток\n123;115\n123;115\n456;42\n123;115");

        Assert.True(result.IsSuccess);
        Assert.Equal("456", Assert.Single(result.Rows).Barcode);

        Assert.Equal([2, 3, 5], result.Failures.Select(failure => failure.LineNumber));

        Assert.All(result.Failures, failure => Assert.Equal(FailureReason.DuplicateBarcode, failure.Reason));

        Assert.Empty(result.Warnings);
    }

    /// <summary>
    /// Проверяет исключение всех записей с противоречивыми остатками
    /// </summary>
    [Fact]
    public async Task ReadAsync_ConflictingDuplicates_ExcludesConflictingRows()
    {
        var result = await ReadFileAsync("баркод;остаток\n123;100\n456;42\n123;200\n123;100");

        Assert.True(result.IsSuccess);
        Assert.Equal("456", Assert.Single(result.Rows).Barcode);
        Assert.Equal([2, 4, 5], [.. result.Failures.Select(failure => failure.LineNumber)]);
        Assert.All(result.Failures, failure => Assert.Equal(FailureReason.ConflictingBarcode, failure.Reason));
        Assert.Empty(result.Warnings);
    }

    /// <summary>
    /// Проверяет диагностику пустой строки внутри файла и пропуск пустых строк в конце
    /// </summary>
    [Fact]
    public async Task ReadAsync_EmptyLines_FlagsOnlyInternalEmptyLine()
    {
        var result = await ReadFileAsync("баркод;остаток\n123;1\n\n456;2\n\n ");

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Rows.Count);
        var failure = Assert.Single(result.Failures);
        Assert.Equal(3, failure.LineNumber);
        Assert.Equal(FailureReason.InvalidRowFormat, failure.Reason);
    }

    /// <summary>
    /// Проверяет обработку файлов без корректного заголовка
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("неверный;заголовок\n123;1")]
    [InlineData("123;1")]
    public async Task ReadAsync_InvalidHeader_ReturnsInvalidFormat(string content)
    {
        var result = await ReadFileAsync(content);

        Assert.Equal(StockFileReadStatus.InvalidFormat, result.Status);
        Assert.Empty(result.Rows);
        Assert.NotNull(result.ErrorMessage);
    }

    /// <summary>
    /// Проверяет корректное чтение файла с заголовком без товарных позиций
    /// </summary>
    [Fact]
    public async Task ReadAsync_HeaderOnly_ReturnsEmptySuccessfulResult()
    {
        var result = await ReadFileAsync("баркод;остаток\n");

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Rows);
        Assert.Empty(result.Failures);
    }

    /// <summary>
    /// Проверяет обработку отсутствующего файла
    /// </summary>
    [Fact]
    public async Task ReadAsync_MissingFile_ReturnsNotFound()
    {
        var result = await _reader.ReadAsync(_filePath, CancellationToken.None);

        Assert.Equal(StockFileReadStatus.NotFound, result.Status);
        Assert.Empty(result.Rows);
    }

    /// <summary>
    /// Проверяет обработку файла, заблокированного другим процессом или потоком
    /// </summary>
    [Fact]
    public async Task ReadAsync_LockedFile_ReturnsReadFailed()
    {
        await File.WriteAllTextAsync(_filePath, "баркод;остаток\n123;1");

        using var locked = new FileStream(_filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var result = await _reader.ReadAsync(_filePath, CancellationToken.None);

        Assert.Equal(StockFileReadStatus.ReadFailed, result.Status);
        Assert.Empty(result.Rows);
    }

    /// <summary>
    /// Проверяет обработку повреждённого файла с BOM UTF-8
    /// </summary>
    [Fact]
    public async Task ReadAsync_InvalidUtf8WithBom_ReturnsInvalidFormat()
    {
        await File.WriteAllBytesAsync(_filePath, [0xEF, 0xBB, 0xBF, 0xFF]);

        var result = await _reader.ReadAsync(_filePath, CancellationToken.None);

        Assert.Equal(StockFileReadStatus.InvalidFormat, result.Status);
        Assert.Empty(result.Rows);
    }

    /// <summary>
    /// Проверяет распространение отмены операции чтения
    /// </summary>
    [Fact]
    public async Task ReadAsync_CancelledOperation_ThrowsCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _reader.ReadAsync(_filePath, cancellation.Token));
    }

    /// <summary>
    /// Создаёт тестовый файл и выполняет его чтение
    /// </summary>
    private async Task<ParseResult> ReadFileAsync(string content, Encoding? encoding = null)
    {
        await File.WriteAllTextAsync(_filePath, content, encoding ?? new UTF8Encoding(false));
        return await _reader.ReadAsync(_filePath, CancellationToken.None);
    }

    /// <summary>
    /// Удаляет временные тестовые файлы и каталог
    /// </summary>
    public void Dispose() => Directory.Delete(_directory, recursive: true);
}