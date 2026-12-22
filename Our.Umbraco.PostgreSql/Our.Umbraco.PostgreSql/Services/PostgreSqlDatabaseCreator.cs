using Microsoft.Extensions.Logging;
using Npgsql;
using Umbraco.Cms.Infrastructure.Persistence;

namespace Our.Umbraco.PostgreSql.Services
{
    /// <summary>
    /// Implements <see cref="IDatabaseCreator" /> for PostgreSQL.
    /// </summary>
    public class PostgreSqlDatabaseCreator : IDatabaseCreator
    {
        private readonly ILogger<PostgreSqlDatabaseCreator> _logger;

        /// <inheritdoc />
        public string ProviderName => Constants.ProviderName;

        public PostgreSqlDatabaseCreator(ILogger<PostgreSqlDatabaseCreator> logger) => _logger = logger;

        public void Create(string connectionString)
        {
            try
            {
                var connectionStringBuilder = new NpgsqlConnectionStringBuilder(connectionString);
                var databaseName = connectionStringBuilder.Database;
                if (string.IsNullOrWhiteSpace(databaseName))
                {
                    throw new ArgumentException("The connection string must specify a database name.", nameof(connectionString));
                }

                if (DatabaseExists(connectionStringBuilder.ConnectionString))
                {
                    _logger.LogDebug("Database already exists.");
                    return;
                }

                connectionStringBuilder.Database = Constants.PostgreSqlDefaultDatabase;
                using NpgsqlDataSource dataSource = new NpgsqlDataSourceBuilder(connectionStringBuilder.ConnectionString).Build();
                using NpgsqlConnection connection = dataSource.OpenConnection();
                _logger.LogDebug("PostgreSql connection established successfully.");

                using NpgsqlCommand command = connection.CreateCommand();
                command.CommandText = $"CREATE DATABASE {new NpgsqlCommandBuilder().QuoteIdentifier(databaseName)}";
                command.ExecuteNonQuery();
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DuplicateDatabase)
            {
                _logger.LogWarning("Database already exists.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while creating the database.");
                throw;
            }
        }

        // An existing database is detected by connecting to it, which needs no access to the maintenance database.
        private static bool DatabaseExists(string connectionString)
        {
            try
            {
                using NpgsqlDataSource dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
                using NpgsqlConnection connection = dataSource.OpenConnection();
                return true;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
            {
                return false;
            }
        }
    }
}
