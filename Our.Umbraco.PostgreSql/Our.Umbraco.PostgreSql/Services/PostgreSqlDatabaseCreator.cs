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

                connectionStringBuilder.Database = "postgres";
                using NpgsqlDataSource dataSource = new NpgsqlDataSourceBuilder(connectionStringBuilder.ConnectionString).Build();
                using NpgsqlConnection connection = dataSource.OpenConnection();
                _logger.LogDebug("PostgreSql connection established successfully.");

                using NpgsqlCommand command = connection.CreateCommand();
                command.CommandText = $"CREATE DATABASE {new NpgsqlCommandBuilder().QuoteIdentifier(databaseName)}";
                command.ExecuteNonQuery();
            }
            catch (PostgresException ex) when (ex.SqlState == "42P04")
            {
                _logger.LogWarning("Database already exists.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while creating the database.");
                throw;
            }
        }
    }
}
