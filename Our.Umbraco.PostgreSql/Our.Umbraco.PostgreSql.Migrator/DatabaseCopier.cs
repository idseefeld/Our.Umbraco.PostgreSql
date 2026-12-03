using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace Our.Umbraco.PostgreSql.Migrator;

/// <summary>
/// Replaces the rows of the PostgreSQL tables with those of SQL Server, in one transaction.
/// </summary>
internal static class DatabaseCopier
{
    public static async Task CopyAsync(SourceDatabase source, TargetDatabase target, CopyPlan plan)
    {
        await using NpgsqlTransaction transaction = await target.Connection.BeginTransactionAsync();

        // Foreign keys are dropped for the copy and recreated afterwards, which checks every row once.
        // Inserting in dependency order wouldn't be enough: umbracoNode references itself, and a moved node can have a parent with a higher id.
        IReadOnlyList<ForeignKey> foreignKeys = await target.GetForeignKeysAsync();
        foreach (ForeignKey foreignKey in foreignKeys)
        {
            await target.ExecuteAsync($"ALTER TABLE {TargetDatabase.QuoteName(foreignKey.Table)} DROP CONSTRAINT {TargetDatabase.QuoteName(foreignKey.Name)}");
        }

        Console.WriteLine($"Dropped {foreignKeys.Count} foreign keys for the copy.");

        await target.ExecuteAsync("TRUNCATE " + string.Join(", ", plan.Tables.Select(x => TargetDatabase.QuoteName(x.TargetName))));
        Console.WriteLine($"Emptied {plan.Tables.Count} tables.");

        foreach (TablePlan table in plan.Tables)
        {
            var stopwatch = Stopwatch.StartNew();
            var rows = await CopyTableAsync(source, target, table);
            Console.WriteLine($"  {table.TargetName,-45} {rows,10:N0} rows  {stopwatch.Elapsed.TotalSeconds,6:F1} s");
        }

        IReadOnlyList<(string Table, string Column)> identityColumns = await target.GetIdentityColumnsAsync();
        foreach ((string table, string column) in identityColumns)
        {
            var quotedTable = TargetDatabase.QuoteName(table);
            var literal = "'" + quotedTable.Replace("'", "''") + "'";
            var columnLiteral = "'" + column.Replace("'", "''") + "'";

            // As the provider does: the next value is exactly the one set, and seeded rows can have negative ids.
            await target.ExecuteAsync(
                $"SELECT setval(pg_get_serial_sequence({literal}, {columnLiteral}), GREATEST(MAX({TargetDatabase.QuoteName(column)}), 0) + 1, false) FROM {quotedTable}");
        }

        Console.WriteLine($"Moved {identityColumns.Count} identity sequences past the copied ids.");

        foreach (ForeignKey foreignKey in foreignKeys)
        {
            try
            {
                await target.ExecuteAsync($"ALTER TABLE {TargetDatabase.QuoteName(foreignKey.Table)} ADD CONSTRAINT {TargetDatabase.QuoteName(foreignKey.Name)} {foreignKey.Definition}");
            }
            catch (PostgresException exception)
            {
                throw new MigratorException(
                    $"The copied rows break foreign key {foreignKey.Name} on {foreignKey.Table} ({foreignKey.Definition}): {exception.MessageText} {exception.Detail} "
                    + "Nothing was written. Check the SQL Server database for orphaned rows.",
                    exception);
            }
        }

        Console.WriteLine($"Recreated {foreignKeys.Count} foreign keys; every copied row satisfies them.");

        await transaction.CommitAsync();
        Console.WriteLine("Committed.");

        await target.ExecuteAsync("ANALYZE");
    }

    private static async Task<long> CopyTableAsync(SourceDatabase source, TargetDatabase target, TablePlan table)
    {
        var columnList = string.Join(", ", table.Columns.Select(x => TargetDatabase.QuoteName(x.Converter.Column.Name)));
        await using SqlDataReader reader = await source.ReadTableAsync(table.SourceName, table.Columns.Select(x => x.Source.Name));
        await using NpgsqlBinaryImporter writer = await target.Connection.BeginBinaryImportAsync(
            $"COPY {TargetDatabase.QuoteName(table.TargetName)} ({columnList}) FROM STDIN (FORMAT BINARY)");

        long rows = 0;
        while (await reader.ReadAsync())
        {
            rows++;
            await writer.StartRowAsync();
            object? firstValue = null;
            for (var i = 0; i < table.Columns.Count; i++)
            {
                ColumnConverter converter = table.Columns[i].Converter;
                if (await reader.IsDBNullAsync(i))
                {
                    await writer.WriteNullAsync();
                    continue;
                }

                var value = reader.GetValue(i);
                if (i == 0)
                {
                    firstValue = value;
                }

                object converted;
                try
                {
                    converted = converter.Convert(value);
                }
                catch (Exception exception) when (exception is InvalidDataException or FormatException or InvalidCastException or OverflowException)
                {
                    throw new MigratorException(
                        $"Cannot copy {table.SourceName}.{converter.Column.Name} in row {rows:N0} ({table.Columns[0].Source.Name} = {firstValue ?? "NULL"}): {exception.Message}. Nothing was written.",
                        exception);
                }

                await writer.WriteAsync(converted, converter.DbType);
            }
        }

        try
        {
            await writer.CompleteAsync();
        }
        catch (PostgresException exception)
        {
            throw new MigratorException($"PostgreSQL refused the rows of {table.TargetName}: {exception.MessageText} {exception.Where} Nothing was written.", exception);
        }

        foreach (ColumnPlan column in table.Columns)
        {
            if (column.Converter.StrippedNulCount > 0)
            {
                Console.WriteLine($"    {column.Converter.StrippedNulCount:N0} values of {column.Converter.Column.Name} contained NUL characters, which PostgreSQL can't store; they were removed.");
            }

            if (column.Converter.RoundedCount > 0)
            {
                Console.WriteLine($"    {column.Converter.RoundedCount:N0} values of {column.Converter.Column.Name} had more decimal places than the column keeps ({column.Converter.Column.NumericScale}); they were rounded.");
            }
        }

        return rows;
    }
}
