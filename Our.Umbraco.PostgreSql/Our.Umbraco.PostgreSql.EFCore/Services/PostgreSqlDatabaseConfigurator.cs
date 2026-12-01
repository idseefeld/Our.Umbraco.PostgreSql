#if UMBRACO_SOURCE
using Microsoft.EntityFrameworkCore;
using Our.Umbraco.PostgreSql.EFCore.Extensions;
using Umbraco.Cms.Persistence.EFCore;

namespace Our.Umbraco.PostgreSql.EFCore.Services
{
    /// <summary>
    ///     Lets <c>UseUmbracoDatabaseProvider</c> configure any DbContext for PostgreSQL.
    /// </summary>
    public class PostgreSqlDatabaseConfigurator : IDatabaseConfigurator
    {
        /// <inheritdoc />
        public bool CanHandle(string providerName)
            => string.Equals(providerName, Constants.ProviderName, StringComparison.InvariantCultureIgnoreCase);

        /// <inheritdoc />
        public void Configure(DbContextOptionsBuilder builder, string connectionString) => builder.UsePostgreSql(connectionString);
    }
}
#endif
