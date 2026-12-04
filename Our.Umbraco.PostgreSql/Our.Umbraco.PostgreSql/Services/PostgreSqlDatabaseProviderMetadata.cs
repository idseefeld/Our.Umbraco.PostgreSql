using Microsoft.Extensions.Logging;
using Npgsql;
using System.Data.Common;
using System.Globalization;
using System.Runtime.Serialization;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Install.Models;
using Umbraco.Cms.Infrastructure.Persistence;
using Umbraco.Extensions;

namespace Our.Umbraco.PostgreSql.Services
{
    [DataContract]
    public class PostgreSqlDatabaseProviderMetadata(ILogger<PackagesService> _logger) : IDatabaseProviderMetadata
    {
        private const int DefaultPort = 5432;

        /// <inheritdoc />
        public Guid Id => new Guid("d1f8c5b2-3e4f-4b6a-9c7e-8f0c1d2e3f4a");

        /// <inheritdoc />
        public int SortOrder => 5;

        /// <inheritdoc />
        public string DisplayName => "PostgreSQL";

        /// <inheritdoc />
        public string DefaultDatabaseName => Constants.UmbracoDefaultDatabaseName;

        /// <inheritdoc />
        public string? ProviderName => Constants.ProviderName;

        /// <inheritdoc />
        public bool SupportsQuickInstall => false;

        /// <inheritdoc />
        public bool IsAvailable => true;

        /// <inheritdoc />
        public bool RequiresServer => true;

        /// <inheritdoc />
        public string? ServerPlaceholder => "localhost:5433";

        /// <inheritdoc />
        public bool RequiresCredentials => true;

        /// <inheritdoc/>
        /// <remarks>
        ///     Credentials are left out of the connection string, so Npgsql authenticates with the method the server
        ///     requests (for example GSSAPI or SSPI, configured in pg_hba.conf).
        /// </remarks>
        public bool SupportsIntegratedAuthentication => true;

        /// <inheritdoc />
        public bool SupportsTrustServerCertificate => true;

        /// <inheritdoc/>
        public bool RequiresConnectionTest => true;

        /// <inheritdoc />
        public bool ForceCreateDatabase => true;

        /// <inheritdoc />
        public bool CanRecognizeConnectionString(string? connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return false;
            }

            try
            {
                var builder = new NpgsqlConnectionStringBuilder(connectionString);
                return string.IsNullOrEmpty(builder.Host) is false && string.IsNullOrEmpty(builder.Database) is false;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <inheritdoc />
        /// <remarks>
        ///     The server is a host name or address, optionally followed by a port as <c>host:port</c> or
        ///     <c>host,port</c>; an IPv6 address with a port is written <c>[address]:port</c>. Returns <c>null</c> when
        ///     the port is not valid.
        /// </remarks>
        public string? GenerateConnectionString(DatabaseModel databaseModel)
        {
            var server = string.IsNullOrWhiteSpace(databaseModel.Server) ? "localhost" : databaseModel.Server.Trim();
            if (TryParseServer(server, out var host, out var port) is false)
            {
                return null;
            }

            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = host,
                Port = port,

                // Trusting the certificate keeps encryption but skips its validation, as on SQL Server.
                // SslMode.Prefer is the default, but we set it explicitly in the connection string.
                // The default Postgres install does not have a certificate, so the default is to connect without encryption.
                SslMode = databaseModel.TrustServerCertificate ? SslMode.Require : SslMode.Prefer,
                Database = string.IsNullOrEmpty(databaseModel.DatabaseName) ? Constants.UmbracoDefaultDatabaseName : databaseModel.DatabaseName,
            };

            if (databaseModel.IntegratedAuth is false)
            {
                builder.Username = databaseModel.Login ?? string.Empty;
                builder.Password = databaseModel.Password ?? string.Empty;
            }

            if (databaseModel.TrustServerCertificate)
            {
                DbProviderFactory factory = PostgreSqlDbProviderFactory.Instance;
                bool canConnect = DbConnectionExtensions.IsConnectionAvailable(builder.ConnectionString, factory);
                if (!canConnect)
                {
                    builder.SslMode = SslMode.Prefer;
                }
                else
                {
                    _logger.LogInformation("Connection to PostgreSQL server succeeded with SSL enabled.");
                }
            }

            return builder.ConnectionString;
        }

        private static bool TryParseServer(string server, out string host, out int port)
        {
            host = server;
            port = DefaultPort;
            string? portText = null;

            if (server.StartsWith('['))
            {
                var end = server.IndexOf(']');
                if (end < 0)
                {
                    return false;
                }

                host = server[1..end];
                var rest = server[(end + 1)..];
                if (rest.Length > 0)
                {
                    if (rest[0] != ':')
                    {
                        return false;
                    }

                    portText = rest[1..];
                }
            }
            else if (server.Contains(','))
            {
                var separator = server.LastIndexOf(',');
                host = server[..separator];
                portText = server[(separator + 1)..];
            }
            else if (server.Count(c => c == ':') == 1)
            {
                var separator = server.IndexOf(':');
                host = server[..separator];
                portText = server[(separator + 1)..];
            }

            if (string.IsNullOrEmpty(host))
            {
                return false;
            }

            return portText is null
                || (int.TryParse(portText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is > 0 and <= 65535);
        }
    }
}
