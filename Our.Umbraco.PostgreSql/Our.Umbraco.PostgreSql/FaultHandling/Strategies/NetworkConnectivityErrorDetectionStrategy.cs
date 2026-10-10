using Npgsql;
using System;
using Umbraco.Cms.Infrastructure.Persistence.FaultHandling;

namespace Our.Umbraco.PostgreSql.FaultHandling.Strategies;

/// <summary>
///     Implements a strategy that detects network connectivity errors such as host not found.
/// </summary>
public class NetworkConnectivityErrorDetectionStrategy : ITransientErrorDetectionStrategy
{
    /// <summary>
    ///     Returns whether the error is worth retrying: a lost or refused connection, or a conflict the server asks the
    ///     client to retry. Lock and command timeouts are not transient; they are reported to the caller.
    /// </summary>
    public bool IsTransient(Exception? ex) => ex switch
    {
        PostgresException postgres => IsTransientSqlState(postgres.SqlState),
        NpgsqlException npgsql => npgsql.InnerException is not TimeoutException && npgsql.IsTransient,
        _ => false,
    };

    private static bool IsTransientSqlState(string sqlState) =>
        sqlState.StartsWith("08", StringComparison.Ordinal) // connection exception
        || sqlState is "40001" or "40P01" // serialization failure, deadlock detected
            or "53300" // too many connections
            or "57P01" or "57P02" or "57P03"; // admin shutdown, crash shutdown, cannot connect now
}
