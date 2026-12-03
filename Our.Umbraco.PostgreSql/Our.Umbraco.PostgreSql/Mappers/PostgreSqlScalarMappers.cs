using System;
using System.Globalization;
using Umbraco.Cms.Infrastructure.Persistence;

namespace Our.Umbraco.PostgreSql.Mappers
{
    public class PostgreSqlGuidScalarMapper : ScalarMapper<Guid>
    {
        protected override Guid Map(object? value) => value switch
        {
            null or DBNull => default,
            Guid guid => guid,
            _ => Guid.Parse($"{value}"),
        };
    }

    public class PostgreSqlDateTimeScalarMapper : ScalarMapper<DateTime>
    {
        protected override DateTime Map(object value) => value switch
        {
            null or DBNull => default,
            DateTime dateTime => dateTime,
            DateTimeOffset dateTimeOffset => dateTimeOffset.UtcDateTime,
            string text => DateTime.Parse(text, CultureInfo.InvariantCulture),
            _ => throw new InvalidCastException($"Cannot convert value '{value}' of type '{value.GetType()}' to DateTime."),
        };
    }

    public class PostgreSqlLongScalarMapper : ScalarMapper<long>
    {
        protected override long Map(object? value) => value is null or DBNull
            ? 0
            : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }
}
