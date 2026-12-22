using Npgsql;

namespace Our.Umbraco.PostgreSql.Services
{
    public static class PostgreSqlExceptionExtensions
    {
        public static bool IsBusyOrLocked(this NpgsqlException ex) =>
        ex.SqlState
            is PostgresErrorCodes.DeadlockDetected
            or PostgresErrorCodes.AdminShutdown
            or PostgresErrorCodes.ActiveSqlTransaction
            or PostgresErrorCodes.TransactionRollback;
    }
}
