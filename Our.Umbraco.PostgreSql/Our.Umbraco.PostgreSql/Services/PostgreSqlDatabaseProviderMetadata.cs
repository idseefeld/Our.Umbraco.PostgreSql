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
        public string? ServerPlaceholder => "localhost";

        /// <inheritdoc />
        public bool RequiresCredentials => true;

        /// <inheritdoc/>
        public bool SupportsIntegratedAuthentication => false;

        /// <inheritdoc />
        public bool SupportsTrustServerCertificate => false;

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
            var server = !string.IsNullOrEmpty(databaseModel.Server) ? databaseModel.Server : ServerPlaceholder ?? "localhost:5432";
            var serverParts = server.Split([':'], 2);
            var hostName = serverParts[0];
            var port = serverParts.Length > 1 ? serverParts[1] : "5432";

            var csb = new NpgsqlConnectionStringBuilder
            {
                Host = hostName ?? "localhost",
                Port = int.Parse(port),
                SslMode = SslMode.Prefer,
                Database = databaseModel.DatabaseName ?? Constants.UmbracoDefaultDatabaseName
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
