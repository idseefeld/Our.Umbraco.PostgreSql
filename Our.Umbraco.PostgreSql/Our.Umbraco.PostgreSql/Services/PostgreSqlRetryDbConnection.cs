using System.Data.Common;
using Umbraco.Cms.Infrastructure.Persistence.FaultHandling;

namespace Our.Umbraco.PostgreSql.Services
{
    public class PostgreSqlRetryDbConnection : RetryDbConnection
    {
        private readonly RetryPolicy _cmdRetryPolicy;
        private readonly IPackagesService? _packagesFixService;

        public PostgreSqlRetryDbConnection(DbConnection connection, RetryPolicy? conRetryPolicy, RetryPolicy? cmdRetryPolicy, IPackagesService? packagesFixService)
            : base(connection, conRetryPolicy, cmdRetryPolicy)
        {
            _cmdRetryPolicy = cmdRetryPolicy ?? RetryPolicy.NoRetry;
            _packagesFixService = packagesFixService;
        }

        protected override DbCommand CreateDbCommand()
            => new PostgreSqlFaultHandlingDbCommand(this, Inner.CreateCommand(), _cmdRetryPolicy, _packagesFixService);
    }
}
