using System.Data.Common;
using NPoco;
using Npgsql;
using StackExchange.Profiling.Data;
using Umbraco.Cms.Infrastructure.Persistence;
using Umbraco.Cms.Infrastructure.Persistence.FaultHandling;
using Umbraco.Extensions;
using UmbracoConstants = Umbraco.Cms.Core.Constants;

namespace Our.Umbraco.PostgreSql.Services
{
    /// <summary>
    ///     Bulk-inserts records with PostgreSQL binary COPY, falling back to batched multi-row inserts.
    /// </summary>
    public class PostgreSqlBatchSqlInsertProvider : IBulkSqlInsertProvider
    {
        public string ProviderName => Constants.ProviderName;

        public int BulkInsertRecords<T>(IUmbracoDatabase database, IEnumerable<T> records)
        {
            T[] recordsArray = [.. records];
            if (recordsArray.Length == 0)
            {
                return 0;
            }

            PocoData pocoData = database.PocoDataFactory.ForType(typeof(T))
                ?? throw new InvalidOperationException("Could not find PocoData for " + typeof(T));

            KeyValuePair<string, PocoColumn>[] columns = pocoData.Columns
                .Where(column => NPocoDatabaseExtensions.IncludeColumn(pocoData, column))
                .ToArray();

            var ownsTransaction = database.InTransaction is false;
            if (ownsTransaction)
            {
                database.BeginTransaction();
            }

            try
            {
                var count = GetNpgsqlConnection(database.Connection) is { } connection
                    ? CopyRecords(database, connection, pocoData, columns, recordsArray)
                    : InsertRecords(database, pocoData, columns, recordsArray);

                if (ownsTransaction)
                {
                    database.CompleteTransaction();
                }

                return count;
            }
            catch
            {
                if (ownsTransaction)
                {
                    database.AbortTransaction();
                }

                throw;
            }
        }

        /// <summary>
        ///     Gets the Npgsql connection underneath any wrapping connections (retry policies, profiling).
        /// </summary>
        public static NpgsqlConnection? GetNpgsqlConnection(DbConnection? connection)
        {
            while (true)
            {
                switch (connection)
                {
                    case NpgsqlConnection npgsqlConnection:
                        return npgsqlConnection;
                    case RetryDbConnection retryConnection:
                        connection = retryConnection.Inner;
                        break;
                    case ProfiledDbConnection profiledConnection:
                        connection = profiledConnection.WrappedConnection;
                        break;
                    default:
                        return null;
                }
            }
        }

        private static int CopyRecords<T>(
            IUmbracoDatabase database,
            NpgsqlConnection connection,
            PocoData pocoData,
            KeyValuePair<string, PocoColumn>[] columns,
            T[] records)
        {
            var tableName = pocoData.TableInfo.TableName;

            // Binary COPY requires each value to be written as the column's exact type.
            Dictionary<string, string> columnTypes = database
                .Fetch<ColumnTypeDto>(
                    "SELECT a.attname AS ColumnName, format_type(a.atttypid, NULL) AS DataTypeName FROM pg_attribute a WHERE a.attrelid = to_regclass(@0) AND a.attnum > 0 AND NOT a.attisdropped",
                    database.DatabaseType.EscapeTableName(tableName))
                .ToDictionary(x => x.ColumnName, x => x.DataTypeName);

            var columnNames = string.Join(", ", columns.Select(c => database.DatabaseType.EscapeSqlIdentifier(c.Key)));
            using NpgsqlBinaryImporter writer = connection.BeginBinaryImport(
                $"COPY {database.DatabaseType.EscapeTableName(tableName)} ({columnNames}) FROM STDIN (FORMAT BINARY)");

            foreach (T record in records)
            {
                writer.StartRow();
                foreach (KeyValuePair<string, PocoColumn> column in columns)
                {
                    var value = GetDatabaseValue(database, pocoData, column.Value, record!);
                    if (value is null)
                    {
                        writer.WriteNull();
                    }
                    else
                    {
                        writer.Write(value, columnTypes[column.Key]);
                    }
                }
            }

            return (int)writer.Complete();
        }

        private static int InsertRecords<T>(
            IUmbracoDatabase database,
            PocoData pocoData,
            KeyValuePair<string, PocoColumn>[] columns,
            T[] records)
        {
            var tableName = database.DatabaseType.EscapeTableName(pocoData.TableInfo.TableName);
            var columnNames = string.Join(", ", columns.Select(c => database.DatabaseType.EscapeSqlIdentifier(c.Key)));
            var recordsPerCommand = columns.Length == 0
                ? records.Length
                : Math.Max(1, UmbracoConstants.Sql.MaxParameterCount / columns.Length);

            var count = 0;
            foreach (IEnumerable<T> batch in records.InGroupsOf(recordsPerCommand))
            {
                var values = new List<object?>();
                var rows = new List<string>();
                foreach (T record in batch)
                {
                    var placeholders = new string[columns.Length];
                    for (var i = 0; i < columns.Length; i++)
                    {
                        placeholders[i] = "@" + values.Count;
                        values.Add(GetDatabaseValue(database, pocoData, columns[i].Value, record!) ?? DBNull.Value);
                    }

                    rows.Add("(" + string.Join(", ", placeholders) + ")");
                }

                count += database.Execute($"INSERT INTO {tableName} ({columnNames}) VALUES {string.Join(", ", rows)}", values.ToArray());
            }

            return count;
        }

        // Applies the same conversions as an NPoco insert: column converters, then the database type's parameter mapping.
        private static object? GetDatabaseValue(IUmbracoDatabase database, PocoData pocoData, PocoColumn column, object record)
        {
            var value = column.GetColumnValue(pocoData, record, (pocoColumn, raw) =>
            {
                foreach (IMapper mapper in database.Mappers)
                {
                    Func<object, object?>? converter = mapper.GetToDbConverter(pocoColumn.ColumnType, pocoColumn.MemberInfoData.MemberInfo);
                    if (converter is not null)
                    {
                        return converter(raw)!;
                    }
                }

                return raw;
            });

            if (value is null || value == DBNull.Value)
            {
                return null;
            }

            value = database.DatabaseType.MapParameterValue(value);
            return value is Enum ? Convert.ChangeType(value, Enum.GetUnderlyingType(value.GetType())) : value;
        }

        private sealed class ColumnTypeDto
        {
            public string ColumnName { get; set; } = null!;

            public string DataTypeName { get; set; } = null!;
        }
    }
}
