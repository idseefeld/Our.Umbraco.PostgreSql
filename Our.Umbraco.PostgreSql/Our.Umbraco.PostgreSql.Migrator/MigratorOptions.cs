namespace Our.Umbraco.PostgreSql.Migrator;

/// <summary>
/// The command and settings given on the command line.
/// </summary>
internal sealed class MigratorOptions
{
    public const string SourceVariable = "UMBRACO_PG_MIGRATE_SOURCE";

    public const string TargetVariable = "UMBRACO_PG_MIGRATE_TARGET";

    /// <summary>
    /// Tables that are never copied. EF Core keeps its migration history per provider, so the target's own history must stay.
    /// </summary>
    public static readonly string[] AlwaysExcludedTables = ["__EFMigrationsHistory"];

    public string Command { get; private init; } = string.Empty;

    public string? SourceConnectionString { get; private init; }

    public string? TargetConnectionString { get; private init; }

    public string SourceSchema { get; private init; } = "dbo";

    public HashSet<string> ExcludedTables { get; } = new(AlwaysExcludedTables, StringComparer.OrdinalIgnoreCase);

    public bool Overwrite { get; private init; }

    public bool AllowVersionMismatch { get; private init; }

    public bool Wipe { get; private init; }

    public bool Yes { get; private init; }

    public static string Usage =>
        """
        Copies an Umbraco database from SQL Server to PostgreSQL.

        Usage: umbraco-pg-migrate <command> [options]

        Commands:
          check     Compare both databases and report what a copy would do. Writes nothing.
          schema    Create the Umbraco schema in the PostgreSQL database (Umbraco's unattended install).
                    The database is created if it doesn't exist. Does nothing if Umbraco is already installed there.
          copy      Copy every table from SQL Server into the PostgreSQL database, replacing its rows.
                    It runs in one transaction: when it fails, the PostgreSQL database is left as it was.
          migrate   schema, then copy.
          wipe      Remove every table, view and sequence in the PostgreSQL schema, and the provider's collation,
                    so that 'migrate' starts from scratch. Lists what it would remove unless --yes is given.

        Options:
          --source <connection string>   SQL Server database to read (or set UMBRACO_PG_MIGRATE_SOURCE).
          --target <connection string>   PostgreSQL database to write (or set UMBRACO_PG_MIGRATE_TARGET).
                                         Its "Search Path" selects the schema; the default is public.
          --source-schema <name>         SQL Server schema holding the Umbraco tables. Default: dbo.
          --exclude <table>[,<table>...] Tables not to copy, in addition to __EFMigrationsHistory.
          --overwrite                    Allow copy into a database that already has content.
          --allow-version-mismatch       Copy even if the two databases are at different Umbraco migration states.
          --wipe                         With migrate: wipe the PostgreSQL schema first (needs --yes).
          --yes                          Confirm wipe or --wipe.

        Stop the site that uses the SQL Server database first: rows written during the copy may be missed.
        """;

    public static MigratorOptions Parse(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            return new MigratorOptions { Command = "help" };
        }

        string? source = Environment.GetEnvironmentVariable(SourceVariable);
        string? target = Environment.GetEnvironmentVariable(TargetVariable);
        var sourceSchema = "dbo";
        var overwrite = false;
        var allowVersionMismatch = false;
        var wipe = false;
        var yes = false;
        var excluded = new List<string>();

        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--source":
                    source = Value(args, ref i);
                    break;
                case "--target":
                    target = Value(args, ref i);
                    break;
                case "--source-schema":
                    sourceSchema = Value(args, ref i);
                    break;
                case "--exclude":
                    excluded.AddRange(Value(args, ref i).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                    break;
                case "--overwrite":
                    overwrite = true;
                    break;
                case "--allow-version-mismatch":
                    allowVersionMismatch = true;
                    break;
                case "--wipe":
                    wipe = true;
                    break;
                case "--yes":
                    yes = true;
                    break;
                default:
                    throw new MigratorException($"Unknown option '{args[i]}'. Run with --help for the list of options.");
            }
        }

        var command = args[0].ToLowerInvariant();
        if (command is not ("check" or "schema" or "copy" or "migrate" or "wipe"))
        {
            throw new MigratorException($"Unknown command '{args[0]}'. Run with --help for the list of commands.");
        }

        if (string.IsNullOrWhiteSpace(target))
        {
            throw new MigratorException($"The PostgreSQL connection string is missing: use --target or set {TargetVariable}.");
        }

        if (wipe && command != "migrate")
        {
            throw new MigratorException("--wipe only applies to migrate. To wipe on its own, use the wipe command.");
        }

        if (command is not ("schema" or "wipe") && string.IsNullOrWhiteSpace(source))
        {
            throw new MigratorException($"The SQL Server connection string is missing: use --source or set {SourceVariable}.");
        }

        var options = new MigratorOptions
        {
            Command = command,
            SourceConnectionString = source,
            TargetConnectionString = target,
            SourceSchema = sourceSchema,
            Overwrite = overwrite,
            AllowVersionMismatch = allowVersionMismatch,
            Wipe = wipe,
            Yes = yes,
        };
        options.ExcludedTables.UnionWith(excluded);
        return options;
    }

    private static string Value(string[] args, ref int i)
    {
        if (i + 1 >= args.Length)
        {
            throw new MigratorException($"Option '{args[i]}' needs a value.");
        }

        return args[++i];
    }
}
