using System.Data.Common;
using System.Globalization;
using NPoco;
using Our.Umbraco.PostgreSql.Extensions;
using Our.Umbraco.PostgreSql.Services;

namespace Our.Umbraco.PostgreSql.Mappers
{
    public class PostgreSqlPocoMapper(IEnumerable<IPostgreSqlFixService> fixServices) : DefaultMapper
    {
        private readonly IPostgreSqlFixService[] _fixServices = [.. fixServices];

        public override Func<object, object?> GetFromDbConverter(Type destType, Type sourceType)
        {
            if (destType == typeof(long))
            {
                return sourceType == typeof(long)
                    ? base.GetFromDbConverter(destType, sourceType)
                    : value => Convert.ToInt64(value, CultureInfo.InvariantCulture);
            }

            if (destType == typeof(Guid))
            {
                return sourceType == typeof(Guid)
                    ? base.GetFromDbConverter(destType, sourceType)
                    : value => Guid.Parse($"{value}");
            }

            if (destType == typeof(Guid?))
            {
                return sourceType == typeof(Guid)
                    ? base.GetFromDbConverter(destType, sourceType)
                    : value => Guid.TryParse($"{value}", out Guid result) ? result : default(Guid?);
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
                return value =>
                {
                    if (value is DateTime result)
                    {
                        return result;
                    }

                    return default(DateTime);
                };
            }

            if (destType == typeof(DateTime?))
            {
                return value =>
                {
                    if (value == null)
                    {
                        return default(DateTime?);
                    }

                    if (value is DateTime result)
                    {
                        return result;
                    }

                    return value;
                };
            }

            return base.GetFromDbConverter(destType, sourceType);
        }

        private static bool IsDateOnlyType(Type type) =>
            type == typeof(DateOnly) || type == typeof(DateOnly?);

        private static bool IsTimeOnlyType(Type type) =>
            type == typeof(TimeOnly) || type == typeof(TimeOnly?);

        private static bool IsNullableType(Type type) =>
            Nullable.GetUnderlyingType(type) != null;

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

            return DateOnly.Parse(value.ToString()!);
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

            return TimeOnly.Parse(value.ToString()!);
        }

        public override Func<object, object> GetParameterConverter(DbCommand dbCommand, Type sourceType)
        {
            foreach (IPostgreSqlFixService fixService in _fixServices)
            {
                Func<object, object>? converter = fixService.GetParameterConverter(dbCommand, sourceType);
                if (converter is not null)
                {
                    return converter;
                }
            }

            return sourceType == typeof(DateTime)
                ? value => value is DateTime dateTime ? dateTime.ToUtcParameterValue() : value
                : base.GetParameterConverter(dbCommand, sourceType);
        }
    }
}
