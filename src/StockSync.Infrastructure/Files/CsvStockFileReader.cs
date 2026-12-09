using System.Globalization;
using System.Text;
using StockSync.Application.Common.Interfaces;
using StockSync.Domain.Enums;
using StockSync.Domain.Models;

namespace StockSync.Infrastructure.Files;

/// <summary>
/// Считывает и разбирает CSV-файлы товарных остатков
/// </summary>
public sealed class CsvStockFileReader : IStockFileReader
{
    /// <summary>
    /// Максимальное допустимое значение остатка товара
    /// </summary>
    private const int MaxAmount = 100000;

    /// <summary>
    /// Кодировка UTF-8 со строгой проверкой входных данных
    /// </summary>
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Подключает поддержку кодировок Windows
    /// </summary>
    static CsvStockFileReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>
    /// Асинхронно считывает снимок файла и возвращает результат его разбора
    /// </summary>
    public async Task<ParseResult> ReadAsync(string filePath, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ct.ThrowIfCancellationRequested();

        var opened = false;
        DateTimeOffset? modifiedAt = null;

        try
        {
            await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
                bufferSize: 4096, options: FileOptions.Asynchronous | FileOptions.SequentialScan);

            opened = true;

            var before = new FileInfo(filePath);
            var expectedLength = before.Length;
            modifiedAt = new DateTimeOffset(before.LastWriteTimeUtc);

            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);

            var after = new FileInfo(filePath);

            if (after.Length != expectedLength || new DateTimeOffset(after.LastWriteTimeUtc) != modifiedAt || buffer.Length != expectedLength || stream.Length != expectedLength)
                return CreateError(StockFileReadStatus.ReadFailed, "Файл изменился в процессе чтения", modifiedAt);

            var text = Decode(buffer.ToArray());
            return Parse(text, modifiedAt.Value, ct);
        }
        catch (FileNotFoundException) when (!opened)
        {
            return CreateError(StockFileReadStatus.NotFound, "Файл остатков не найден");
        }
        catch (DirectoryNotFoundException) when (!opened)
        {
            return CreateError(StockFileReadStatus.NotFound, "Каталог файла остатков не найден");
        }
        catch (DecoderFallbackException)
        {
            return CreateError(StockFileReadStatus.InvalidFormat, "Не удалось декодировать файл остатков", modifiedAt);
        }
        catch (UnauthorizedAccessException)
        {
            return CreateError(StockFileReadStatus.ReadFailed, "Отсутствует доступ к файлу остатков", modifiedAt);
        }
        catch (IOException)
        {
            return CreateError(StockFileReadStatus.ReadFailed, "Не удалось прочитать файл остатков", modifiedAt);
        }
    }

    /// <summary>
    /// Декодирует содержимое файла в UTF-8 или Windows-1251
    /// </summary>
    private static string Decode(byte[] bytes)
    {
        ReadOnlySpan<byte> utf8Bom = [0xEF, 0xBB, 0xBF];

        if (bytes.AsSpan().StartsWith(utf8Bom))
            return Utf8.GetString(bytes, utf8Bom.Length, bytes.Length - utf8Bom.Length);

        try
        {
            return Utf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1251, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes);
        }
    }

    /// <summary>
    /// Проверяет заголовок, разбирает строки и исключает все повторяющиеся штрихкоды
    /// </summary>
    private static ParseResult Parse(string text, DateTimeOffset modifiedAt, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var lines = text.Split('\n');

        if (!IsValidHeader(lines[0]))
            return CreateError(StockFileReadStatus.InvalidFormat, "Ожидается заголовок «баркод;остаток»", modifiedAt);

        var rows = new List<StockRow>();
        var failures = new List<ParseFailure>();

        var barcodeCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        var lastLineIndex = lines.Length - 1;

        while (lastLineIndex > 0 && string.IsNullOrWhiteSpace(lines[lastLineIndex]))
            lastLineIndex--;

        for (var index = 1; index <= lastLineIndex; index++)
        {
            ct.ThrowIfCancellationRequested();

            var line = lines[index];
            var separatorIndex = line.IndexOf(';');

            var barcode = (separatorIndex >= 0 ? line[..separatorIndex] : line).Trim();

            if (barcode.Length > 0 && barcode.All(character => character is >= '0' and <= '9'))
                barcodeCounts[barcode] = barcodeCounts.GetValueOrDefault(barcode) + 1;

            var row = ParseRow(line, index + 1, failures);

            if (row is not null)
                rows.Add(row);
        }

        for (var index = 0; index < failures.Count; index++)
        {
            var failure = failures[index];

            if (failure.Barcode is { } barcode && barcodeCounts.GetValueOrDefault(barcode) > 1)
            {
                failures[index] = failure with
                {
                    Details = failure.Details + ". Штрихкод также повторяется в CSV"
                };
            }
        }

        var uniqueRows = ResolveDuplicates(rows, barcodeCounts, failures, ct);

        ct.ThrowIfCancellationRequested();

        return new ParseResult
        {
            Status = StockFileReadStatus.Success,
            Rows = uniqueRows,
            Failures = [.. failures.OrderBy(
            failure => failure.LineNumber)],
            Warnings = [],
            FileModifiedAt = modifiedAt
        };
    }

    /// <summary>
    /// Проверяет соответствие заголовка поддерживаемому формату файла
    /// </summary>
    private static bool IsValidHeader(string line)
    {
        var columns = line.Split(';', StringSplitOptions.TrimEntries);

        if (columns.Length != 2)
            return false;

        return (string.Equals(columns[0], "баркод", StringComparison.OrdinalIgnoreCase) && string.Equals(columns[1], "остаток", StringComparison.OrdinalIgnoreCase)) ||
            (string.Equals(columns[0], "barcode", StringComparison.OrdinalIgnoreCase) && string.Equals(columns[1], "balance", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Разбирает и проверяет отдельную строку файла остатков
    /// </summary>
    private static StockRow? ParseRow(string line, int lineNumber, List<ParseFailure> failures)
    {
        var columns = line.Split(';', StringSplitOptions.TrimEntries);

        if (columns.Length != 2)
        {
            failures.Add(CreateFailure(lineNumber, columns.Length > 0 && !string.IsNullOrWhiteSpace(columns[0]) ? columns[0] : null, 
                FailureReason.InvalidRowFormat, "Строка должна содержать ровно две колонки"));

            return null;
        }

        var barcode = columns[0];

        if (barcode.Length == 0 || !barcode.All(character => character is >= '0' and <= '9'))
        {
            failures.Add(CreateFailure(lineNumber, barcode.Length == 0 ? null : barcode, FailureReason.InvalidBarcode,
                "Штрихкод должен содержать только цифры"));

            return null;
        }

        if (!long.TryParse(columns[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var amount))
        {
            failures.Add(CreateFailure(lineNumber, barcode, FailureReason.InvalidAmount, "Остаток должен быть целым числом"));
            return null;
        }

        if (amount < 0)
        {
            failures.Add(CreateFailure(lineNumber, barcode, FailureReason.NegativeAmount, "Остаток не может быть отрицательным"));
            return null;
        }

        if (amount > MaxAmount)
        {
            failures.Add(CreateFailure(lineNumber, barcode, FailureReason.AmountLimitExceeded, $"Остаток превышает допустимое значение {MaxAmount}"));
            return null;
        }

        return new StockRow
        {
            LineNumber = lineNumber,
            Barcode = barcode,
            Amount = (int)amount
        };
    }

    /// <summary>
    /// Исключает все вхождения повторяющихся штрихкодов независимо от значений товарных остатков
    /// </summary>
    private static List<StockRow> ResolveDuplicates(IEnumerable<StockRow> rows, Dictionary<string, int> barcodeCounts, 
        List<ParseFailure> failures, CancellationToken ct)
    {
        var result = new List<StockRow>();

        foreach (var group in rows.GroupBy(row => row.Barcode, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();

            if (barcodeCounts[group.Key] == 1)
            {
                result.Add(group.First());
                continue;
            }

            var firstAmount = group.First().Amount;

            var hasConflictingAmounts = group.Any(row => row.Amount != firstAmount);

            var reason = hasConflictingAmounts ? FailureReason.ConflictingBarcode : FailureReason.DuplicateBarcode;

            var details = hasConflictingAmounts ? "Для одного штрихкода указаны разные остатки" : "Штрихкод повторяется в CSV. Все вхождения исключены";

            foreach (var row in group)
                failures.Add(CreateFailure(row.LineNumber, row.Barcode, reason, details));
        }

        return result;
    }

    /// <summary>
    /// Создаёт диагностическую информацию об отдельной строке файла
    /// </summary>
    private static ParseFailure CreateFailure(int lineNumber, string? barcode, FailureReason reason, string details)
    {
        return new ParseFailure
        {
            LineNumber = lineNumber,
            Barcode = barcode,
            Reason = reason,
            Details = details
        };
    }

    /// <summary>
    /// Создаёт результат ошибки чтения или формата файла целиком
    /// </summary>
    private static ParseResult CreateError(StockFileReadStatus status, string message, DateTimeOffset? modifiedAt = null)
    {
        return new ParseResult
        {
            Status = status,
            ErrorMessage = message,
            FileModifiedAt = modifiedAt
        };
    }
}