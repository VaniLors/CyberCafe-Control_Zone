using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CyberCafe.Data;

/// <summary>
/// SQLite no ordena ni compara DateTimeOffset directamente. Guardamos las fechas
/// como ticks UTC (entero de 64 bits), lo que permite ORDER BY y filtros por rango.
/// </summary>
public sealed class DateTimeOffsetToUtcTicksConverter : ValueConverter<DateTimeOffset, long>
{
    public DateTimeOffsetToUtcTicksConverter()
        : base(
            value => value.UtcTicks,
            value => new DateTimeOffset(value, TimeSpan.Zero))
    {
    }
}
