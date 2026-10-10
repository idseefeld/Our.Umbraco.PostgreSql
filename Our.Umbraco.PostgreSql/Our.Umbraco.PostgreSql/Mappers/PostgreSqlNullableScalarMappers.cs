using System;
using System.Globalization;
using Umbraco.Cms.Infrastructure.Persistence;

namespace Our.Umbraco.PostgreSql.Mappers
{
    public class PostgreSqlNullableGuidScalarMapper : ScalarMapper<Guid?>
    {
        protected override Guid? Map(object? value) => value switch
        {
            null or DBNull => default,
            Guid guid => guid,
            _ => Guid.TryParse($"{value}", out Guid result) ? result : default(Guid?),
        };
    }

    public class PostgreSqlNullableDateTimeScalarMapper : ScalarMapper<DateTime?>
    {
        protected override DateTime? Map(object value) => value switch
        {
            null or DBNull => default,
            DateTime dateTime => dateTime,
            DateTimeOffset dateTimeOffset => dateTimeOffset.UtcDateTime,
            string text => DateTime.Parse(text, CultureInfo.InvariantCulture),
            _ => throw new InvalidCastException($"Cannot convert value '{value}' of type '{value.GetType()}' to DateTime."),
        };
    }

    public class PostgreSqlNullableLongScalarMapper : ScalarMapper<long?>
    {
        protected override long? Map(object? value) => value switch
        {
            null or DBNull => default,
            long number => number,
            int number => number,
            _ => long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out long result) ? result : default(long?),
        };
    }
}
