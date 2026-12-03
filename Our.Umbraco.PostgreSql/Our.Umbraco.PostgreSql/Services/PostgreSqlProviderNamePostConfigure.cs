using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Configuration.Models;

namespace Our.Umbraco.PostgreSql.Services
{
    /// <summary>
    ///     Accepts the standard Npgsql invariant name for connection strings that use this provider.
    /// </summary>
    /// <remarks>
    ///     Umbraco resolves every provider service by the configured provider name, so the standard name is mapped to
    ///     <see cref="Constants.ProviderName" />, the name this provider registers its services under.
    /// </remarks>
    public class PostgreSqlProviderNamePostConfigure : IPostConfigureOptions<ConnectionStrings>
    {
        /// <inheritdoc />
        public void PostConfigure(string? name, ConnectionStrings options)
        {
            if (string.Equals(options.ProviderName, Constants.InvariantProviderName, StringComparison.OrdinalIgnoreCase))
            {
                options.ProviderName = Constants.ProviderName;
            }
        }
    }
}
