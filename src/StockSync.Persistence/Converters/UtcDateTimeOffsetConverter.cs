using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace StockSync.Persistence.Converters;

/// <summary>
/// Преобразует дату и время в количество тиков UTC для хранения и сортировки в SQLite
/// </summary>
internal sealed class UtcDateTimeOffsetConverter : ValueConverter<DateTimeOffset, long>
{
    /// <summary>
    /// Создаёт преобразователь даты и времени с сохранением точности и приведением к UTC
    /// </summary>
    public UtcDateTimeOffsetConverter() : base(value => value.UtcTicks, value => new DateTimeOffset(value, TimeSpan.Zero)) { }
}