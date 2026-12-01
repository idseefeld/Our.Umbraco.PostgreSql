using System.Diagnostics;
using System.Globalization;
using Our.Umbraco.PostgreSql.Migrator;

// Numbers in the report look the same on every machine, and survive consoles that can't show a narrow no-break space.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

try
{
    MigratorOptions options = MigratorOptions.Parse(args);
    switch (options.Command)
    {
        case "help":
            Console.WriteLine(MigratorOptions.Usage);
            return 0;
        case "check":
            return await CheckAsync(options);
        case "schema":
            await SchemaAsync(options);
            return 0;
        case "copy":
            return await CopyAsync(options);
        case "migrate":
            if (options.Wipe && !await WipeAsync(options))
            {
                return 1;
            }

            await SchemaAsync(options);
            return await CopyAsync(options);
        case "wipe":
            return await WipeAsync(options) ? 0 : 1;
    }

    return 1;
}
catch (MigratorException exception)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine("Error: " + exception.Message);
    return 1;
}

static async Task<int> CheckAsync(MigratorOptions options)
{
    await using SourceDatabase source = await SourceDatabase.OpenAsync(options.SourceConnectionString!, options.SourceSchema);
    Console.WriteLine($"Connected to SQL Server: {source.Description}.");

    if (!await TargetDatabase.DatabaseExistsAsync(options.TargetConnectionString!))
    {
        Console.WriteLine("The PostgreSQL server answers, but the database doesn't exist yet. The 'schema' command creates it; run 'check' again afterwards.");
        return 1;
    }

    await using TargetDatabase target = await TargetDatabase.OpenAsync(options.TargetConnectionString!);
    CopyPlan plan = await CopyPlan.CreateAsync(source, target, options);

    Console.WriteLine($"From  SQL Server  {source.Description}, migration state {plan.SourceState ?? "none"}");
    Console.WriteLine($"To    PostgreSQL  {target.Description}, migration state {plan.TargetState ?? "none"}");
    Console.WriteLine();
    foreach (TablePlan table in plan.Tables)
    {
        Console.WriteLine($"  {table.SourceName,-45} {table.SourceRowCount,10:N0} rows  {table.Columns.Count,3} columns");
    }

    Console.WriteLine($"  {plan.Tables.Count} tables, {plan.Tables.Sum(x => x.SourceRowCount):N0} rows. Not copied: {string.Join(", ", options.ExcludedTables.Order())}.");
    if (plan.TargetDocumentCount > 0)
    {
        plan.Warnings.Add($"The PostgreSQL database already has {plan.TargetDocumentCount:N0} documents; copy replaces them only with --overwrite.");
    }

    PrintIssues(plan);
    Console.WriteLine();
    Console.WriteLine(plan.Errors.Count == 0 ? "The copy can run." : "Fix the errors above before copying.");
    return plan.Errors.Count == 0 ? 0 : 1;
}

static async Task SchemaAsync(MigratorOptions options)
{
    if (await TargetDatabase.DatabaseExistsAsync(options.TargetConnectionString!))
    {
        await using TargetDatabase existing = await TargetDatabase.OpenAsync(options.TargetConnectionString!);
        if (await existing.GetKeyValueAsync(CopyPlan.CoreMigrationStateKey) is string state)
        {
            Console.WriteLine($"Umbraco is already installed in {existing.Description} (migration state {state}); the schema is left as it is.");
            return;
        }
    }

    Console.WriteLine("Creating the Umbraco schema in PostgreSQL (Umbraco's unattended install)...");
    var stopwatch = Stopwatch.StartNew();
    await SchemaInstaller.InstallAsync(options.TargetConnectionString!);

    await using TargetDatabase target = await TargetDatabase.OpenAsync(options.TargetConnectionString!);
    Console.WriteLine(
        $"Installed in {target.Description}: {(await target.GetTablesAsync()).Count} tables, migration state {await target.GetKeyValueAsync(CopyPlan.CoreMigrationStateKey)}, "
        + $"{stopwatch.Elapsed.TotalSeconds:F0} s.");
}

static async Task<int> CopyAsync(MigratorOptions options)
{
    await using SourceDatabase source = await SourceDatabase.OpenAsync(options.SourceConnectionString!, options.SourceSchema);
    await using TargetDatabase target = await TargetDatabase.OpenAsync(options.TargetConnectionString!);
    CopyPlan plan = await CopyPlan.CreateAsync(source, target, options);

    if (plan.TargetDocumentCount > 0 && !options.Overwrite)
    {
        plan.Errors.Add($"The PostgreSQL database already has {plan.TargetDocumentCount:N0} documents. Use --overwrite to replace all its content.");
    }

    PrintIssues(plan);
    if (plan.Errors.Count > 0)
    {
        Console.Error.WriteLine("Nothing was copied.");
        return 1;
    }

    Console.WriteLine($"Copying {plan.Tables.Count} tables from {source.Description} to {target.Description}...");
    var stopwatch = Stopwatch.StartNew();
    await DatabaseCopier.CopyAsync(source, target, plan);

    var mismatches = 0;
    foreach (TablePlan table in plan.Tables)
    {
        var sourceRows = await source.CountRowsAsync(table.SourceName);
        var targetRows = await target.CountRowsAsync(table.TargetName);
        if (sourceRows != targetRows)
        {
            mismatches++;
            Console.WriteLine($"  {table.TargetName}: {sourceRows:N0} rows in SQL Server, {targetRows:N0} in PostgreSQL. Was the site still running?");
        }
    }

    Console.WriteLine(mismatches == 0
        ? $"Done in {stopwatch.Elapsed.TotalSeconds:F0} s: {plan.Tables.Sum(x => x.SourceRowCount):N0} rows; every table has as many rows as in SQL Server."
        : $"Done in {stopwatch.Elapsed.TotalSeconds:F0} s, but {mismatches} tables differ in row count.");
    Console.WriteLine("Next: point the site at PostgreSQL, copy its media files, and start it. Umbraco rebuilds its search indexes on start.");
    return mismatches == 0 ? 0 : 1;
}

static async Task<bool> WipeAsync(MigratorOptions options)
{
    if (!await TargetDatabase.DatabaseExistsAsync(options.TargetConnectionString!))
    {
        Console.WriteLine("The PostgreSQL database doesn't exist; there is nothing to wipe.");
        return true;
    }

    await using TargetDatabase target = await TargetDatabase.OpenAsync(options.TargetConnectionString!);
    IReadOnlyList<(string Kind, string Name)> objects = await target.GetWipeListAsync();
    if (objects.Count == 0)
    {
        Console.WriteLine($"{target.Description} is already empty.");
        return true;
    }

    var summary = string.Join(", ", objects.GroupBy(x => x.Kind).Select(x => $"{x.Count()} {x.Key.ToLowerInvariant()}{(x.Count() > 1 ? "s" : string.Empty)}"));
    if (!options.Yes)
    {
        Console.WriteLine($"Wiping {target.Description} would remove {summary}:");
        foreach ((string kind, string name) in objects)
        {
            Console.WriteLine($"  {kind,-18} {name}");
        }

        Console.Error.WriteLine("Nothing was removed. Run again with --yes to remove them.");
        return false;
    }

    await target.WipeAsync(objects);
    Console.WriteLine($"Wiped {target.Description}: removed {summary}.");
    return true;
}

static void PrintIssues(CopyPlan plan)
{
    if (plan.Warnings.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("Warnings:");
        plan.Warnings.ForEach(x => Console.WriteLine("  - " + x));
    }

    if (plan.Errors.Count > 0)
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine("Errors:");
        plan.Errors.ForEach(x => Console.Error.WriteLine("  - " + x));
    }
}
