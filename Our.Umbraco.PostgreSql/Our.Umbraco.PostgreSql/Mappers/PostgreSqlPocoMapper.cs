using NPoco;
using Our.Umbraco.PostgreSql.Services;
using System;
using System.Data.Common;
using System.Globalization;

namespace Our.Umbraco.PostgreSql.Mappers
{
    public class PostgreSqlPocoMapper(IEnumerable<IPostgreSqlFixService> fixServices) : DefaultMapper
    {
        public override Func<object, object?> GetFromDbConverter(Type destType, Type sourceType)
        {
            if (destType == typeof(long))
            {
                return value => Convert.ToInt64(value, CultureInfo.InvariantCulture);
            }

            if (destType == typeof(Guid))
            {
                return value => value is Guid guid ? guid : Guid.Parse($"{value}");
            }

            if (destType == typeof(Guid?))
            {
                return value => value is Guid guid ? guid : Guid.TryParse($"{value}", out Guid result) ? result : default(Guid?);
            }

            if (IsDateOnlyType(destType))
            {
                return value => ConvertToDateOnly(value, IsNullableType(destType));
            }

            if (IsTimeOnlyType(destType))
            {
                return value => ConvertToTimeOnly(value, IsNullableType(destType));
            }

            if (destType == typeof(DateTime))
            {
                return value => ConvertToDateTime(value);
            }

            if (destType == typeof(DateTime?))
            {
                return value => value is null ? default(DateTime?) : ConvertToDateTime(value);
            }

            return base.GetFromDbConverter(destType, sourceType);
        }

        public override Func<object, object> GetParameterConverter(DbCommand dbCommand, Type sourceType)
        {
            Func<object, object> rVal = base.GetParameterConverter(dbCommand, sourceType);

            if (rVal == null)
            {
                foreach (var fixService in fixServices)
                {
                    rVal = fixService.GetParameterConverter(dbCommand, sourceType);
                    if (rVal != null)
                    {
                        break;
                    }
                }
            }

            return rVal ?? (value => value is DateTime dateTime ? ToUniversalTime(dateTime) : value);
        }

        // Npgsql only writes UTC values to timestamptz columns. Umbraco stores UTC, so a value without a kind is taken as UTC.
        private static DateTime ToUniversalTime(DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };

        private static bool IsDateOnlyType(Type type) =>
            type == typeof(DateOnly) || type == typeof(DateOnly?);

        private static bool IsTimeOnlyType(Type type) =>
            type == typeof(TimeOnly) || type == typeof(TimeOnly?);

        private static bool IsNullableType(Type type) =>
            Nullable.GetUnderlyingType(type) != null;

        private static DateTime ConvertToDateTime(object value) => value switch
        {
            DateTime dateTime => dateTime,
            DateTimeOffset dateTimeOffset => dateTimeOffset.UtcDateTime,
            DateOnly dateOnly => dateOnly.ToDateTime(TimeOnly.MinValue),
            _ => Convert.ToDateTime(value, CultureInfo.InvariantCulture),
        };

        private static object? ConvertToDateOnly(object? value, bool isNullable)
        {
            if (value is null)
            {
                return isNullable ? null : default(DateOnly);
            }

            if (value is DateTime dt)
            {
                return DateOnly.FromDateTime(dt);
            }

            return DateOnly.Parse(value.ToString()!, CultureInfo.InvariantCulture);
        }

        private static object? ConvertToTimeOnly(object? value, bool isNullable)
        {
            if (value is null)
            {
                return isNullable ? null : default(TimeOnly);
            }

            if (value is DateTime dt)
            {
                return TimeOnly.FromDateTime(dt);
            }

            return TimeOnly.Parse(value.ToString()!, CultureInfo.InvariantCulture);
        }
    }
}
