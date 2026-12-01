using System;
using System.Collections.Generic;
using System.Text;
using Npgsql;

namespace Our.Umbraco.PostgreSql.Services
{
    public static class PostgreSqlExceptionExtensions
    {
        public static bool IsBusyOrLocked(this NpgsqlException ex) =>
            ex is PostgresException
            {
                SqlState: PostgresErrorCodes.DeadlockDetected
                    or PostgresErrorCodes.AdminShutdown
                    or PostgresErrorCodes.ActiveSqlTransaction
                    or PostgresErrorCodes.TransactionRollback
            };
    }
}
