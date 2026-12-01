# umbraco-pg-migrate

Moves an Umbraco database from SQL Server to PostgreSQL. It:

1. creates the Umbraco schema in PostgreSQL by running Umbraco's own unattended install, so the tables, indexes, collations and keys are exactly what a fresh PostgreSQL install gets;
2. copies every table from SQL Server into it, row by row, replacing what the install seeded.

The tool builds against the same sources as the test site: the Umbraco checkout at `$(UmbracoRepositoryRoot)` and the development provider project. The schema it creates is therefore the one that version of Umbraco expects.

## Build

```powershell
dotnet build "D:\d\Umbraco PostgreSQL\Our.Umbraco.PostgreSql\Our.Umbraco.PostgreSql.Migrator"
```

The executable is `bin\Debug\net10.0\umbraco-pg-migrate.exe`.

## Use

```powershell
$env:UMBRACO_PG_MIGRATE_SOURCE = 'Server=myserver;Database=umbraco;Integrated Security=true;TrustServerCertificate=true'
$env:UMBRACO_PG_MIGRATE_TARGET = 'Host=localhost;Port=5432;Database=umbraco;Username=postgres;Password=...'

umbraco-pg-migrate check     # compare the two databases; writes nothing
umbraco-pg-migrate migrate   # schema, then copy
```

The connection strings can also be passed with `--source` and `--target`. The environment variables keep passwords out of the shell history.

| Command | What it does |
|---|---|
| `check` | Reports the tables, row counts and anything that stops or limits a copy. Writes nothing. Needs the PostgreSQL schema to exist. |
| `schema` | Creates the PostgreSQL database if it doesn't exist, then installs the Umbraco schema. Does nothing if Umbraco is already installed there. |
| `copy` | Copies the data into an existing Umbraco schema. |
| `migrate` | `schema`, then `copy`. With `--wipe --yes`, wipes the target schema first. |
| `wipe` | Removes every table, view and sequence in the target schema, and the provider's `umbraco_ci` collation, so that `migrate` starts from scratch. The schema itself and other kinds of objects stay. Without `--yes` it only lists what it would remove. |

| Option | Meaning |
|---|---|
| `--source-schema <name>` | SQL Server schema of the Umbraco tables. Default `dbo`. |
| `--exclude <t1,t2>` | Tables not to copy. `__EFMigrationsHistory` is never copied: EF Core keeps its history per provider. |
| `--overwrite` | Allow a copy into a database that already has documents. |
| `--allow-version-mismatch` | Copy even if the databases are at different Umbraco migration states. |
| `--wipe` | With `migrate`: run `wipe` first. |
| `--yes` | Confirm `wipe` or `--wipe`. |

When a connection fails, the tool prints the settings it used (the password only as its length), whether each address of the host answers on the port, every error in the chain, and the likely cause.

For a SQL Server container reached through WSL or Docker Desktop, write `Server=127.0.0.1,1433`, not `localhost`. `localhost` also resolves to `::1`, and the relay accepts that IPv6 connection without forwarding it, so the connection times out (error 258).

To use a schema other than `public`, create it and select it with `Search Path=<schema>` in the target connection string. The site must then use the same connection string.

## Before you run it

- **Same Umbraco version.** The SQL Server database must be at the migration state of the Umbraco version the tool was built with. Upgrade the SQL Server site first. `check` compares the two states and the copy refuses to run if they differ.
- **Stop the SQL Server site.** Rows written during the copy may be missed. The tool compares row counts at the end and reports any difference.
- **Packages.** Tables that exist only in SQL Server, for example those of a package, are reported and not copied. Install the same packages on the PostgreSQL site, let them create their tables, then run `copy --overwrite`. Umbraco Forms, License and Commerce are not supported by the provider here.

## What the copy does

- All of it happens in one PostgreSQL transaction. If anything fails, nothing is written, so `copy` can simply be run again. Use `wipe` when the schema itself has to be recreated, for example after a provider fix.
- Foreign keys are dropped for the copy and recreated afterwards, which checks every copied row once. A row that breaks one is reported by constraint.
- Identity sequences are moved past the copied ids, so new content gets fresh ids.
- Dates are taken as UTC, which is how Umbraco stores them.
- Decimal property values must fit PostgreSQL's `numeric(20,9)`: 11 integer digits, where SQL Server allows 32. A larger value stops the copy with the table, column and row. Values with more than 9 decimal places would be rounded and reported, but SQL Server keeps only 6.
- NUL characters in text, which PostgreSQL can't store, are removed and reported.
- Users, members and their password hashes are copied as they are, so everyone logs in with their existing password.

## After the copy

1. Point the site at PostgreSQL (`ConnectionStrings:umbracoDbDSN`, provider name `Npgsql`) and reference the PostgreSQL provider.
2. Copy the media files (`wwwroot/media`, or the blob storage the site uses). They aren't in the database.
3. Start the site. Umbraco rebuilds its search indexes on start; the database cache is copied with the rest.
