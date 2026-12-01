namespace Our.Umbraco.PostgreSql.EFCore.Interceptors;

/// <summary>
///     No longer used. EF Core logs failed commands through its own logging.
/// </summary>
[Obsolete("No longer registered and has no effect. Scheduled for removal in the next major version.")]
public class DbCommandInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
{
}
