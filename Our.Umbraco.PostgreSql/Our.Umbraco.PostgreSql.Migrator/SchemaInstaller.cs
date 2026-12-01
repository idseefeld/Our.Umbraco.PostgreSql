using System.Security.Cryptography;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Services;
using Umbraco.Extensions;

namespace Our.Umbraco.PostgreSql.Migrator;

/// <summary>
/// Creates the Umbraco schema the way a site does on first start: by booting Umbraco with unattended install enabled.
/// </summary>
/// <remarks>
/// The install also seeds default data and an administrator; the copy replaces all of it.
/// Umbraco runs in a temporary folder, so its logs and data files don't land next to the tool.
/// </remarks>
internal static class SchemaInstaller
{
    public static async Task InstallAsync(string connectionString)
    {
        var contentRoot = Path.Combine(Path.GetTempPath(), "umbraco-pg-migrate", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(contentRoot);

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = contentRoot,
            EnvironmentName = Environments.Production,
        });

        // Added last, so environment variables meant for a site on this machine can't redirect the install.
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:umbracoDbDSN"] = connectionString,
            ["ConnectionStrings:umbracoDbDSN_ProviderName"] = "Npgsql",
            ["Umbraco:CMS:Global:InstallMissingDatabase"] = "true",
            ["Umbraco:CMS:Unattended:InstallUnattended"] = "true",
            ["Umbraco:CMS:Unattended:UpgradeUnattended"] = "false",
            ["Umbraco:CMS:Unattended:UnattendedUserName"] = "Migration",
            ["Umbraco:CMS:Unattended:UnattendedUserEmail"] = "migration@example.com",
            ["Umbraco:CMS:Unattended:UnattendedUserPassword"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)),
            ["Umbraco:CMS:ModelsBuilder:ModelsMode"] = "Nothing",
            ["Serilog:MinimumLevel:Default"] = "Warning",
        });

        builder.CreateUmbracoBuilder()
            .AddBackOffice()
            .AddWebsite()
            .AddComposers()
            .Build();

        WebApplication app = builder.Build();
        try
        {
            await app.BootUmbracoAsync();

            IRuntimeState state = app.Services.GetRequiredService<IRuntimeState>();
            if (state.Level != RuntimeLevel.Run)
            {
                var reason = state.BootFailedException?.InnerException?.Message ?? state.BootFailedException?.Message ?? state.Reason.ToString();
                throw new MigratorException(
                    $"Umbraco didn't install: it stopped at level {state.Level} ({reason}). The log is in {Path.Combine(contentRoot, "umbraco", "Logs")}.");
            }
        }
        finally
        {
            await app.Services.GetRequiredService<IRuntime>().StopAsync(CancellationToken.None);
            await app.DisposeAsync();
        }

        try
        {
            Directory.Delete(contentRoot, recursive: true);
        }
        catch (IOException)
        {
            // Log files can stay locked for a moment; the temporary folder is left behind then.
        }
    }
}
