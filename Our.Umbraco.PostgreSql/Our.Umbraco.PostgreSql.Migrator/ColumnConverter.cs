using System.Globalization;
using NpgsqlTypes;

namespace Our.Umbraco.PostgreSql.Migrator;

/// <summary>
/// Turns a value read from SQL Server into the value written to one PostgreSQL column.
/// </summary>
internal sealed class ColumnConverter
{
    private readonly Func<object, object> _convert;

    private ColumnConverter(TargetColumn column, NpgsqlDbType dbType, Func<object, object> convert)
    {
        Column = column;
        DbType = dbType;
        _convert = convert;
    }

    public TargetColumn Column { get; }

    public NpgsqlDbType DbType { get; }

    /// <summary>
    /// Gets how many values lost characters that PostgreSQL can't store (NUL).
    /// </summary>
    public int StrippedNulCount { get; private set; }

    /// <summary>
    /// Gets how many values had more decimal places than the column keeps, and were rounded.
    /// </summary>
    public int RoundedCount { get; private set; }

    /// <summary>
    /// Creates the converter for a column, or returns null when its type isn't supported.
    /// </summary>
    public static ColumnConverter? TryCreate(TargetColumn column)
    {
        ColumnConverter? converter = null;
        converter = column.TypeName switch
        {
            "bool" => new ColumnConverter(column, NpgsqlDbType.Boolean, value => value is bool b ? b : System.Convert.ToBoolean(value, CultureInfo.InvariantCulture)),
            "int2" => new ColumnConverter(column, NpgsqlDbType.Smallint, value => System.Convert.ToInt16(value, CultureInfo.InvariantCulture)),
            "int4" => new ColumnConverter(column, NpgsqlDbType.Integer, value => System.Convert.ToInt32(value, CultureInfo.InvariantCulture)),
            "int8" => new ColumnConverter(column, NpgsqlDbType.Bigint, value => System.Convert.ToInt64(value, CultureInfo.InvariantCulture)),
            "float4" => new ColumnConverter(column, NpgsqlDbType.Real, value => System.Convert.ToSingle(value, CultureInfo.InvariantCulture)),
            "float8" => new ColumnConverter(column, NpgsqlDbType.Double, value => System.Convert.ToDouble(value, CultureInfo.InvariantCulture)),
            "numeric" => new ColumnConverter(column, NpgsqlDbType.Numeric, value => converter!.ToNumeric(value)),
            "uuid" => new ColumnConverter(column, NpgsqlDbType.Uuid, value => value is Guid g ? g : Guid.Parse(System.Convert.ToString(value, CultureInfo.InvariantCulture)!)),
            "text" => new ColumnConverter(column, NpgsqlDbType.Text, value => converter!.ToText(value)),
            "varchar" => new ColumnConverter(column, NpgsqlDbType.Varchar, value => converter!.ToText(value)),
            "bpchar" => new ColumnConverter(column, NpgsqlDbType.Char, value => converter!.ToText(value)),
            "json" => new ColumnConverter(column, NpgsqlDbType.Json, value => converter!.ToText(value)),
            "jsonb" => new ColumnConverter(column, NpgsqlDbType.Jsonb, value => converter!.ToText(value)),
            "timestamptz" => new ColumnConverter(column, NpgsqlDbType.TimestampTz, value => ToUtc(value)),
            "timestamp" => new ColumnConverter(column, NpgsqlDbType.Timestamp, value => DateTime.SpecifyKind(ToUtc(value), DateTimeKind.Unspecified)),
            "date" => new ColumnConverter(column, NpgsqlDbType.Date, value => ToUtc(value).Date),
            "bytea" => new ColumnConverter(column, NpgsqlDbType.Bytea, value => (byte[])value),
            _ => null,
        };
        return converter;
    }

    public object Convert(object value) => _convert(value);

    // Umbraco stores dates in UTC. SQL Server datetime columns carry no kind, so a value without one is taken as UTC,
    // as the provider does when it writes.
    private static DateTime ToUtc(object value) => value switch
    {
        DateTime { Kind: DateTimeKind.Utc } dateTime => dateTime,
        DateTime { Kind: DateTimeKind.Local } dateTime => dateTime.ToUniversalTime(),
        DateTime dateTime => DateTime.SpecifyKind(dateTime, DateTimeKind.Utc),
        DateTimeOffset dateTimeOffset => dateTimeOffset.UtcDateTime,
        _ => DateTime.SpecifyKind(System.Convert.ToDateTime(value, CultureInfo.InvariantCulture), DateTimeKind.Utc),
    };

    private string ToText(object value)
    {
        var text = value switch
        {
            string s => s,
            Guid g => g.ToString("D"),
            _ => System.Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
        };

        if (text.Contains('\0'))
        {
            StrippedNulCount++;
            text = text.Replace("\0", string.Empty);
        }

        // PostgreSQL counts characters, .NET counts UTF-16 units: only count code points when the quick check fails.
        if (Column.MaxLength is int maxLength && text.Length > maxLength && text.EnumerateRunes().Count() > maxLength)
        {
            throw new InvalidDataException($"the text is {text.EnumerateRunes().Count()} characters long, and the column holds {maxLength}");
        }

        return text;
    }

    private decimal ToNumeric(object value)
    {
        var number = System.Convert.ToDecimal(value, CultureInfo.InvariantCulture);

        if (Column.NumericPrecision is int precision && Column.NumericScale is int scale)
        {
            var integerDigits = precision - scale;
            if (integerDigits < 29 && Math.Abs(decimal.Truncate(number)) >= Pow10(integerDigits))
            {
                throw new InvalidDataException($"{number.ToString(CultureInfo.InvariantCulture)} has more than the {integerDigits} integer digits the column holds (numeric({precision},{scale}))");
            }

            if (decimal.Round(number, scale) != number)
            {
                RoundedCount++;
            }
        }

        return number;
    }

    private static decimal Pow10(int exponent)
    {
        var result = 1m;
        for (var i = 0; i < exponent; i++)
        {
            result *= 10;
        }

        return result;
    }
}
