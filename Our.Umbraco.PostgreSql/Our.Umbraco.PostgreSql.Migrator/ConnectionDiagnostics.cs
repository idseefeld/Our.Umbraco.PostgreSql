using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace Our.Umbraco.PostgreSql.Migrator;

/// <summary>
/// Describes a failed connection: the settings that were used (never the password itself), whether the server port
/// answers at all, every error in the chain, and what usually causes it.
/// </summary>
internal static class ConnectionDiagnostics
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    public static async Task<MigratorException> SqlServerFailureAsync(string connectionString, Exception exception)
    {
        var report = new StringBuilder("Cannot connect to the SQL Server database.");
        SqlConnectionStringBuilder settings;
        try
        {
            settings = new SqlConnectionStringBuilder(connectionString);
        }
        catch (Exception parseException)
        {
            return InvalidConnectionString("SQL Server", parseException);
        }

        (string host, int? port, string? instance) = ParseSqlServerDataSource(settings.DataSource);
        var isLocalDb = host.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase);

        report.AppendLine().AppendLine().AppendLine("Connection used:");
        Line(report, "Server", settings.DataSource);
        Line(report, "Host", host);
        Line(report, "Port", isLocalDb ? "none (LocalDB uses a named pipe)" : port?.ToString() ?? (instance is null ? "1433 (default)" : $"resolved by SQL Server Browser (UDP 1434) for instance {instance}"));
        Line(report, "Database", string.IsNullOrEmpty(settings.InitialCatalog) ? "(the login's default database)" : settings.InitialCatalog);
        if (settings.IntegratedSecurity)
        {
            Line(report, "Authentication", $"Windows (integrated), as {Environment.UserDomainName}\\{Environment.UserName}");
        }
        else
        {
            Line(report, "Authentication", settings.Authentication == SqlAuthenticationMethod.NotSpecified ? "SQL Server login" : settings.Authentication.ToString());
            Line(report, "User", string.IsNullOrEmpty(settings.UserID) ? "(none)" : settings.UserID);
            Line(report, "Password", DescribePassword(settings.Password));
        }

        Line(report, "Encrypt", settings.Encrypt.ToString());
        Line(report, "Trust server certificate", settings.TrustServerCertificate.ToString());
        Line(report, "Connect timeout", $"{settings.ConnectTimeout} s");

        var addressCount = isLocalDb ? 0 : await AppendProbeAsync(report, host, port ?? 1433, instance is not null && port is null);

        AppendErrors(report, exception);
        AppendSqlServerHints(report, exception, settings, host, addressCount);
        return new MigratorException(report.ToString().TrimEnd(), exception);
    }

    public static async Task<MigratorException> PostgreSqlFailureAsync(string connectionString, Exception exception, string? databaseOverride = null)
    {
        var report = new StringBuilder("Cannot connect to the PostgreSQL database.");
        NpgsqlConnectionStringBuilder settings;
        try
        {
            settings = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception parseException)
        {
            return InvalidConnectionString("PostgreSQL", parseException);
        }

        report.AppendLine().AppendLine().AppendLine("Connection used:");
        Line(report, "Host", settings.Host ?? "(none)");
        Line(report, "Port", settings.Port.ToString());
        Line(report, "Database", databaseOverride is null
            ? settings.Database ?? "(none: the user name is used)"
            : $"{databaseOverride} (server's maintenance database, to check whether {settings.Database} exists)");
        Line(report, "User", settings.Username ?? "(none: the operating system user is used)");
        Line(report, "Password", DescribePassword(settings.Password) + (string.IsNullOrEmpty(settings.Passfile) ? string.Empty : $"; passfile {settings.Passfile}"));
        Line(report, "SSL mode", settings.SslMode.ToString());
        Line(report, "Search path", string.IsNullOrEmpty(settings.SearchPath) ? "(server default)" : settings.SearchPath);
        Line(report, "Timeout", $"{settings.Timeout} s");

        if (!string.IsNullOrEmpty(settings.Host) && !settings.Host.StartsWith('/'))
        {
            await AppendProbeAsync(report, settings.Host.Split(',')[0], settings.Port, usesBrowser: false);
        }

        AppendErrors(report, exception);
        AppendPostgreSqlHints(report, exception);
        return new MigratorException(report.ToString().TrimEnd(), exception);
    }

    private static MigratorException InvalidConnectionString(string kind, Exception exception)
        => new($"The {kind} connection string is invalid: {exception.Message}", exception);

    private static (string Host, int? Port, string? Instance) ParseSqlServerDataSource(string dataSource)
    {
        var value = dataSource.Trim();
        foreach (var prefix in new[] { "tcp:", "np:", "lpc:", "admin:" })
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                value = value[prefix.Length..];
                break;
            }
        }

        int? port = null;
        var comma = value.LastIndexOf(',');
        if (comma >= 0)
        {
            port = int.TryParse(value[(comma + 1)..].Trim(), out var parsed) ? parsed : null;
            value = value[..comma];
        }

        string? instance = null;
        var slash = value.IndexOf('\\');
        if (slash >= 0)
        {
            instance = value[(slash + 1)..];
            value = value[..slash];
        }

        if (value is "." or "(local)")
        {
            value = "localhost";
        }

        return (value.Trim(), port, instance);
    }

    private static string DescribePassword(string? password)
        => string.IsNullOrEmpty(password) ? "(none)" : $"given, {password.Length} characters (not shown)";

    private static void Line(StringBuilder report, string name, string value)
        => report.Append("  ").Append((name + ":").PadRight(26)).AppendLine(value);

    // Tells a network problem (nothing listens) apart from a protocol or login problem (the port answers).
    // Each address of the host is tried on its own: localhost is both ::1 and 127.0.0.1, and a port relay
    // (WSL, Docker Desktop) can accept a connection on one without forwarding it to the server.
    private static async Task<int> AppendProbeAsync(StringBuilder report, string host, int port, bool usesBrowser)
    {
        report.AppendLine();
        if (usesBrowser)
        {
            report.AppendLine("Network check: skipped, the port of a named instance is looked up through SQL Server Browser.");
            return 0;
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host);
        }
        catch (SocketException socketException)
        {
            report.AppendLine($"Network check: the host name '{host}' doesn't resolve ({socketException.SocketErrorCode}).");
            return 0;
        }

        report.AppendLine($"Network check: '{host}' resolves to {string.Join(", ", addresses.Select(x => x.ToString()))}; TCP port {port}:");
        var accepting = 0;
        foreach (IPAddress address in addresses)
        {
            string result;
            try
            {
                using var client = new TcpClient(address.AddressFamily);
                using var timeout = new CancellationTokenSource(ProbeTimeout);
                await client.ConnectAsync(address, port, timeout.Token);
                accepting++;
                result = "accepts connections";
            }
            catch (OperationCanceledException)
            {
                result = $"no answer within {ProbeTimeout.TotalSeconds:F0} s (firewall, or nothing listening)";
            }
            catch (SocketException socketException)
            {
                result = $"{socketException.SocketErrorCode} ({socketException.Message.Trim()})";
            }

            report.AppendLine($"  {address,-26}{result}");
        }

        report.AppendLine(accepting > 0
            ? "  The port answers, so the failure is in the protocol, encryption or login, or in a relay that accepts without forwarding."
            : "  Nothing answers: check the host, the port, the firewall, and that the server is running.");
        return addresses.Length;
    }

    private static void AppendErrors(StringBuilder report, Exception exception)
    {
        report.AppendLine().AppendLine("Errors, outermost first:");
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            var detail = current switch
            {
                SqlException sql => $" (number {sql.Number}, class {sql.Class}, state {sql.State})",
                PostgresException postgres => $" (SQLSTATE {postgres.SqlState}{(string.IsNullOrEmpty(postgres.Detail) ? string.Empty : ", " + postgres.Detail)})",
                SocketException socket => $" (socket error {socket.SocketErrorCode})",
                System.ComponentModel.Win32Exception win32 => $" (Win32 error {win32.NativeErrorCode})",
                _ => string.Empty,
            };
            report.AppendLine($"  {current.GetType().Name}: {current.Message.Trim()}{detail}");

            if (current is SqlException { Errors.Count: > 1 } multiple)
            {
                foreach (SqlError error in multiple.Errors)
                {
                    report.AppendLine($"    - {error.Message} (number {error.Number}, state {error.State})");
                }
            }
        }
    }

    private static void AppendSqlServerHints(StringBuilder report, Exception exception, SqlConnectionStringBuilder settings, string host, int addressCount)
    {
        var hints = new List<string>();
        SqlException? sql = Find<SqlException>(exception);
        var messages = string.Join(" ", Chain(exception).Select(x => x.Message));

        switch (sql?.Number)
        {
            case 18456:
                hints.Add("The server rejected the login. Check the user name and password, and that SQL Server authentication (mixed mode) is enabled. The server's error log gives the exact reason (for a container: docker logs <name>).");
                break;
            case 4060:
                hints.Add($"The login works but the database '{settings.InitialCatalog}' can't be opened: it doesn't exist or the login has no access to it.");
                break;
            case -2 or 258:
                if (addressCount > 1)
                {
                    hints.Add($"The connection timed out although the port answers, and '{host}' has several addresses. A port relay (WSL, Docker Desktop) "
                        + "can accept the IPv6 connection (::1) without forwarding it. Use the IPv4 address instead, for example Server=127.0.0.1,"
                        + $"{(settings.DataSource.Contains(',') ? settings.DataSource[(settings.DataSource.LastIndexOf(',') + 1)..].Trim() : "1433")}.");
                }

                hints.Add("If the server has just started, wait until its log says it is ready for client connections.");
                break;
        }

        if (messages.Contains("certificate", StringComparison.OrdinalIgnoreCase) || messages.Contains("pre-login handshake", StringComparison.OrdinalIgnoreCase))
        {
            hints.Add(settings.TrustServerCertificate
                ? "The encryption handshake failed even though the certificate is trusted. Check that the server supports TLS 1.2 or later, or try Encrypt=false."
                : "The encryption handshake failed. A server with a self-signed certificate (such as the SQL Server container) needs TrustServerCertificate=true, or Encrypt=false.");
        }

        if (messages.Contains("connection was forcibly closed", StringComparison.OrdinalIgnoreCase) || messages.Contains("Connection reset", StringComparison.OrdinalIgnoreCase))
        {
            hints.Add("The server closed the connection during the handshake. That happens while SQL Server is still starting, and with encryption mismatches.");
        }

        AppendHints(report, hints);
    }

    private static void AppendPostgreSqlHints(StringBuilder report, Exception exception)
    {
        var hints = new List<string>();
        switch (Find<PostgresException>(exception)?.SqlState)
        {
            case "28P01":
                hints.Add("Wrong password for this user.");
                break;
            case "28000":
                hints.Add("The server refuses this user, host or database combination (pg_hba.conf), or the role doesn't exist.");
                break;
            case "3D000":
                hints.Add("The database doesn't exist. The 'schema' command creates it.");
                break;
            case "57P03":
                hints.Add("The server is starting up; try again in a moment.");
                break;
        }

        AppendHints(report, hints);
    }

    private static void AppendHints(StringBuilder report, List<string> hints)
    {
        if (hints.Count == 0)
        {
            return;
        }

        report.AppendLine().AppendLine("Likely cause:");
        hints.ForEach(x => report.AppendLine("  - " + x));
    }

    private static IEnumerable<Exception> Chain(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
        }
    }

    private static T? Find<T>(Exception exception)
        where T : Exception
        => Chain(exception).OfType<T>().FirstOrDefault();
}
