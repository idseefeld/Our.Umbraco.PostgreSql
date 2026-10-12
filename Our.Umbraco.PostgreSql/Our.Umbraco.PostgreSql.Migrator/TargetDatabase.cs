using Npgsql;

namespace Our.Umbraco.PostgreSql.Migrator;

/// <summary>
/// The PostgreSQL database being written. Everything happens in the schema the connection's search path selects.
/// </summary>
internal sealed class TargetDatabase : IAsyncDisposable
{
    private TargetDatabase(NpgsqlConnection connection, string schema)
    {
        Connection = connection;
        Schema = schema;
    }

    public NpgsqlConnection Connection { get; }

    public string Schema { get; }

    public string Description => $"{Connection.Host}:{Connection.Port}/{Connection.Database}, schema {Schema}";

    public static async Task<TargetDatabase> OpenAsync(string connectionString)
    {
        NpgsqlConnection? connection = null;
        try
        {
            connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
        }
        catch (Exception exception)
        {
            if (connection is not null)
            {
                await connection.DisposeAsync();
            }

            throw await ConnectionDiagnostics.PostgreSqlFailureAsync(connectionString, exception);
        }

        await using var command = new NpgsqlCommand("SELECT current_schema()", connection);
        if (await command.ExecuteScalarAsync() is not string schema)
        {
            await connection.DisposeAsync();
            throw new MigratorException("The PostgreSQL connection has no current schema: the schemas in its search path don't exist.");
        }

        return new TargetDatabase(connection, schema);
    }

    /// <summary>
    /// Tells whether the database exists, by connecting to the server's maintenance database instead.
    /// </summary>
    public static async Task<bool> DatabaseExistsAsync(string connectionString)
    {
        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception exception)
        {
            throw await ConnectionDiagnostics.PostgreSqlFailureAsync(connectionString, exception);
        }

        var database = builder.Database;
        builder.Database = "postgres";
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        try
        {
            await connection.OpenAsync();
        }
        catch (Exception exception)
        {
            throw await ConnectionDiagnostics.PostgreSqlFailureAsync(connectionString, exception, databaseOverride: "postgres");
        }

        await using var command = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", connection);
        command.Parameters.AddWithValue("name", database ?? string.Empty);
        return await command.ExecuteScalarAsync() is not null;
    }

    public async Task<IReadOnlyList<string>> GetTablesAsync()
    {
        var tables = new List<string>();
        await using NpgsqlCommand command = Command(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = current_schema() AND table_type = 'BASE TABLE' ORDER BY table_name");
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }

    public async Task<IReadOnlyList<TargetColumn>> GetColumnsAsync(string table)
    {
        var columns = new List<TargetColumn>();
        await using NpgsqlCommand command = Command(
            """
            SELECT column_name, udt_name, is_nullable = 'YES', column_default IS NOT NULL OR is_identity = 'YES',
                   character_maximum_length, numeric_precision, numeric_scale
            FROM information_schema.columns
            WHERE table_schema = current_schema() AND table_name = @table
            ORDER BY ordinal_position
            """);
        command.Parameters.AddWithValue("table", table);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            columns.Add(new TargetColumn(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetBoolean(2),
                reader.GetBoolean(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                reader.IsDBNull(5) ? null : reader.GetInt32(5),
                reader.IsDBNull(6) ? null : reader.GetInt32(6)));
        }

        return columns;
    }

    public async Task<long> CountRowsAsync(string table)
    {
        await using NpgsqlCommand command = Command($"SELECT count(*) FROM {QuoteName(table)}");
        return (long)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>
    /// Reads the value stored under a key in umbracoKeyValue, or null when the key or the table is missing.
    /// </summary>
    public async Task<string?> GetKeyValueAsync(string key)
    {
        if (!await TableExistsAsync("umbracoKeyValue"))
        {
            return null;
        }

        await using NpgsqlCommand command = Command("""SELECT "value" FROM "umbracoKeyValue" WHERE "key" = @key""");
        command.Parameters.AddWithValue("key", key);
        return await command.ExecuteScalarAsync() as string;
    }

    public async Task<bool> TableExistsAsync(string table)
    {
        await using NpgsqlCommand command = Command(
            "SELECT 1 FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = @table");
        command.Parameters.AddWithValue("table", table);
        return await command.ExecuteScalarAsync() is not null;
    }

    public async Task<IReadOnlyList<ForeignKey>> GetForeignKeysAsync()
    {
        var foreignKeys = new List<ForeignKey>();
        await using NpgsqlCommand command = Command(
            """
            SELECT con.conname, rel.relname, pg_get_constraintdef(con.oid)
            FROM pg_constraint con
            JOIN pg_class rel ON rel.oid = con.conrelid
            JOIN pg_namespace ns ON ns.oid = rel.relnamespace
            WHERE con.contype = 'f' AND ns.nspname = current_schema()
            ORDER BY rel.relname, con.conname
            """);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            foreignKeys.Add(new ForeignKey(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        }

        return foreignKeys;
    }

    public async Task<IReadOnlyList<(string Table, string Column)>> GetIdentityColumnsAsync()
    {
        var columns = new List<(string, string)>();
        await using NpgsqlCommand command = Command(
            """
            SELECT table_name, column_name FROM information_schema.columns
            WHERE table_schema = current_schema() AND (is_identity = 'YES' OR column_default LIKE 'nextval(%')
            ORDER BY table_name
            """);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            columns.Add((reader.GetString(0), reader.GetString(1)));
        }

        return columns;
    }

    public async Task ExecuteAsync(string sql)
    {
        await using NpgsqlCommand command = Command(sql);
        await command.ExecuteNonQueryAsync();
    }

    public static string QuoteName(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    public ValueTask DisposeAsync() => Connection.DisposeAsync();

    private NpgsqlCommand Command(string sql) => new(sql, Connection) { CommandTimeout = 0 };
}

internal sealed record TargetColumn(
    string Name,
    string TypeName,
    bool IsNullable,
    bool HasDefault,
    int? MaxLength,
    int? NumericPrecision,
    int? NumericScale);

internal sealed record ForeignKey(string Name, string Table, string Definition);
