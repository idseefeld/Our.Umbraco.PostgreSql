using System.Data.Common;
using NPoco;
using StackExchange.Profiling;
using StackExchange.Profiling.Data;

namespace Our.Umbraco.PostgreSql.Interceptors
{
    /// <summary>
    ///     Wraps PostgreSQL connections with MiniProfiler for performance profiling.
    /// </summary>
    public class PostgreSqlAddMiniProfilerInterceptor : PostgreSqlConnectionInterceptor
    {
        /// <inheritdoc />
        public override DbConnection OnConnectionOpened(IDatabase database, DbConnection conn)
            => new ProfiledDbConnection(conn, MiniProfiler.Current);
    }
}
