namespace Our.Umbraco.PostgreSql.EFCore.Interceptors;

/// <summary>
///     A command interceptor without any behaviour of its own.
/// </summary>
[Obsolete("Does nothing and is not registered by UsePostgreSql. Scheduled for removal in Umbraco 19.")]
public class DbCommandInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
{
}
