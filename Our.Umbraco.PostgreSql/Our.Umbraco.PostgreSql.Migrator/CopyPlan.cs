namespace Our.Umbraco.PostgreSql.Migrator;

/// <summary>
/// What a copy would do: which tables and columns are paired, and what stops or limits it.
/// </summary>
internal sealed class CopyPlan
{
    public const string CoreMigrationStateKey = "Umbraco.Core.Upgrader.State+Umbraco.Core";

    public List<TablePlan> Tables { get; } = [];

    /// <summary>
    /// Gets the problems that prevent a copy.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets what the copy leaves out or changes.
    /// </summary>
    public List<string> Warnings { get; } = [];

    public string? SourceState { get; private set; }

    public string? TargetState { get; private set; }

    public long TargetDocumentCount { get; private set; }

    public static async Task<CopyPlan> CreateAsync(SourceDatabase source, TargetDatabase target, MigratorOptions options)
    {
        var plan = new CopyPlan();

        plan.SourceState = await source.GetKeyValueAsync(CoreMigrationStateKey);
        plan.TargetState = await target.GetKeyValueAsync(CoreMigrationStateKey);
        if (plan.SourceState is null)
        {
            plan.Errors.Add($"The SQL Server database ({source.Description}) has no Umbraco migration state: it isn't an installed Umbraco database.");
        }

        if (plan.TargetState is null)
        {
            plan.Errors.Add($"The PostgreSQL database ({target.Description}) has no Umbraco schema. Run the 'schema' command first.");
        }
        else if (plan.SourceState is not null && !string.Equals(plan.SourceState, plan.TargetState, StringComparison.OrdinalIgnoreCase))
        {
            var message = $"The databases are at different Umbraco migration states (SQL Server {plan.SourceState}, PostgreSQL {plan.TargetState}). "
                + "Upgrade the SQL Server site to the Umbraco version this tool was built with, then run again.";
            if (options.AllowVersionMismatch)
            {
                plan.Warnings.Add(message);
            }
            else
            {
                plan.Errors.Add(message + " (--allow-version-mismatch copies anyway.)");
            }
        }

        if (plan.TargetState is null)
        {
            return plan;
        }

        if (await target.TableExistsAsync("umbracoDocument"))
        {
            plan.TargetDocumentCount = await target.CountRowsAsync("umbracoDocument");
        }

        IReadOnlyList<string> sourceTables = await source.GetTablesAsync();
        var targetTables = (await target.GetTablesAsync()).ToDictionary(x => x, StringComparer.OrdinalIgnoreCase);

        foreach (var sourceTable in sourceTables)
        {
            if (options.ExcludedTables.Contains(sourceTable))
            {
                continue;
            }

            if (!targetTables.Remove(sourceTable, out var targetTable))
            {
                plan.Warnings.Add($"Table {sourceTable} exists only in SQL Server and is not copied. If it belongs to a package, install the package on the PostgreSQL site and run the copy again.");
                continue;
            }

            plan.Tables.Add(await PlanTableAsync(source, target, sourceTable, targetTable, plan));
        }

        foreach (var targetTable in targetTables.Keys.Where(x => !options.ExcludedTables.Contains(x)))
        {
            plan.Warnings.Add($"Table {targetTable} exists only in PostgreSQL and keeps its rows.");
        }

        return plan;
    }

    private static async Task<TablePlan> PlanTableAsync(SourceDatabase source, TargetDatabase target, string sourceTable, string targetTable, CopyPlan plan)
    {
        IReadOnlyList<SourceColumn> sourceColumns = await source.GetColumnsAsync(sourceTable);
        var targetColumns = (await target.GetColumnsAsync(targetTable)).ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
        var table = new TablePlan(sourceTable, targetTable, await source.CountRowsAsync(sourceTable));

        foreach (SourceColumn sourceColumn in sourceColumns)
        {
            if (!targetColumns.Remove(sourceColumn.Name, out TargetColumn? targetColumn))
            {
                plan.Errors.Add($"Column {sourceTable}.{sourceColumn.Name} exists only in SQL Server: its data would be lost.");
                continue;
            }

            ColumnConverter? converter = ColumnConverter.TryCreate(targetColumn);
            if (converter is null)
            {
                plan.Errors.Add($"Column {targetTable}.{targetColumn.Name} has type {targetColumn.TypeName}, which the copy doesn't support.");
                continue;
            }

            table.Columns.Add(new ColumnPlan(sourceColumn, converter));
        }

        foreach (TargetColumn targetColumn in targetColumns.Values)
        {
            if (!targetColumn.IsNullable && !targetColumn.HasDefault)
            {
                plan.Errors.Add($"Column {targetTable}.{targetColumn.Name} exists only in PostgreSQL and requires a value.");
            }
            else
            {
                plan.Warnings.Add($"Column {targetTable}.{targetColumn.Name} exists only in PostgreSQL and gets its default.");
            }
        }

        return table;
    }
}

internal sealed class TablePlan(string sourceName, string targetName, long sourceRowCount)
{
    public string SourceName { get; } = sourceName;

    public string TargetName { get; } = targetName;

    public long SourceRowCount { get; } = sourceRowCount;

    public List<ColumnPlan> Columns { get; } = [];
}

internal sealed record ColumnPlan(SourceColumn Source, ColumnConverter Converter);
