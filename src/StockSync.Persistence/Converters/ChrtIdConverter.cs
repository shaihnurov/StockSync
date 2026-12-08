using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace StockSync.Persistence.Converters;

/// <summary>
/// Преобразует беззнаковый 64-битный идентификатор размера товара в строку для хранения в SQLite
/// </summary>
internal sealed class ChrtIdConverter : ValueConverter<ulong, string>
{
    /// <summary>
    /// Создаёт преобразователь идентификаторов без потери точности
    /// </summary>
    public ChrtIdConverter() : base(value => value.ToString(CultureInfo.InvariantCulture),
        value => ulong.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture)) { }
}