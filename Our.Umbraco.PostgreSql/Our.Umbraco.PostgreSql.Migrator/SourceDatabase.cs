using System.Data;
using Microsoft.Data.SqlClient;

namespace Our.Umbraco.PostgreSql.Migrator;

/// <summary>
/// The SQL Server database being read.
/// </summary>
internal sealed class SourceDatabase : IAsyncDisposable
{
    private readonly SqlConnection _connection;

    private SourceDatabase(SqlConnection connection, string schema)
    {
        _connection = connection;
        Schema = schema;
    }

    public string Schema { get; }

    public string Description => $"{_connection.DataSource}/{_connection.Database}, schema {Schema}";

    public static async Task<SourceDatabase> OpenAsync(string connectionString, string schema)
    {
        SqlConnection? connection = null;
        try
        {
            connection = new SqlConnection(connectionString);
            await connection.OpenAsync();
        }
        catch (Exception exception)
        {
            if (connection is not null)
            {
                await connection.DisposeAsync();
            }

            throw await ConnectionDiagnostics.SqlServerFailureAsync(connectionString, exception);
        }

        return new SourceDatabase(connection, schema);
    }

    public async Task<IReadOnlyList<string>> GetTablesAsync()
    {
        var tables = new List<string>();
        await using SqlCommand command = Command(
            "SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = @schema AND TABLE_TYPE = 'BASE TABLE' ORDER BY TABLE_NAME");
        command.Parameters.AddWithValue("@schema", Schema);
        await using SqlDataReader reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }

    public async Task<IReadOnlyList<SourceColumn>> GetColumnsAsync(string table)
    {
        var columns = new List<SourceColumn>();
        await using SqlCommand command = Command(
            "SELECT COLUMN_NAME, DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @table ORDER BY ORDINAL_POSITION");
        command.Parameters.AddWithValue("@schema", Schema);
        command.Parameters.AddWithValue("@table", table);
        await using SqlDataReader reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            columns.Add(new SourceColumn(reader.GetString(0), reader.GetString(1)));
        }

        return columns;
    }

    public async Task<long> CountRowsAsync(string table)
    {
        await using SqlCommand command = Command($"SELECT COUNT_BIG(*) FROM {QuoteTable(table)}");
        return (long)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>
    /// Reads the value stored under a key in umbracoKeyValue, or null when the key or the table is missing.
    /// </summary>
    public async Task<string?> GetKeyValueAsync(string key)
    {
        await using SqlCommand command = Command(
            $"IF OBJECT_ID(@table) IS NOT NULL SELECT [value] FROM {QuoteTable("umbracoKeyValue")} WHERE [key] = @key");
        command.Parameters.AddWithValue("@table", $"{QuoteName(Schema)}.{QuoteName("umbracoKeyValue")}");
        command.Parameters.AddWithValue("@key", key);
        return await command.ExecuteScalarAsync() as string;
    }

    public async Task<SqlDataReader> ReadTableAsync(string table, IEnumerable<string> columns)
    {
        SqlCommand command = Command($"SELECT {string.Join(", ", columns.Select(QuoteName))} FROM {QuoteTable(table)}");
        return await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private static string QuoteName(string name) => "[" + name.Replace("]", "]]") + "]";

    private string QuoteTable(string table) => QuoteName(Schema) + "." + QuoteName(table);

    private SqlCommand Command(string sql) => new(sql, _connection) { CommandTimeout = 0 };
}

internal sealed record SourceColumn(string Name, string DataType);
