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
        private const string DuplicateDatabase = "42P04";

        private readonly ILogger<PostgreSqlDatabaseCreator> _logger;

        public PostgreSqlDatabaseCreator(ILogger<PostgreSqlDatabaseCreator> logger) => _logger = logger;

        /// <inheritdoc />
        public string ProviderName => Constants.ProviderName;

        /// <summary>
        ///     Creates the database named in the connection string, if it does not already exist.
        /// </summary>
        /// <param name="connectionString">The connection string of the database to create.</param>
        /// <remarks>
        ///     The database does not exist yet, so the statement runs on the server's maintenance database. The name
        ///     cannot be parameterised, so it is quoted as an identifier.
        /// </remarks>
        public void Create(string connectionString)
        {
            var database = new NpgsqlConnectionStringBuilder(connectionString).Database;
            if (string.IsNullOrEmpty(database))
            {
                return;
            }

            var maintenanceConnectionString = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Database = Constants.PostgreSqlDefaultDatabase,
            }.ConnectionString;

            using var connection = new NpgsqlConnection(maintenanceConnectionString);
            connection.Open();

            using (var exists = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", connection))
            {
                exists.Parameters.AddWithValue("name", database);
                if (exists.ExecuteScalar() is not null)
                {
                    return;
                }
            }

            try
            {
                using var create = new NpgsqlCommand($"CREATE DATABASE {PostgreSqlSyntaxProvider.QuoteIdentifier(database)}", connection);
                create.ExecuteNonQuery();
                _logger.LogInformation("Created database {Database}.", database);
            }
            catch (PostgresException ex) when (ex.SqlState == DuplicateDatabase)
            {
                // Created concurrently since the check above.
            }
        }
    }
}
