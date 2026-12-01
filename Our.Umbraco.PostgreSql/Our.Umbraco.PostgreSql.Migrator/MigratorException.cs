namespace Our.Umbraco.PostgreSql.Migrator;

/// <summary>
/// A failure the user can act on. Only its message is shown.
/// </summary>
internal sealed class MigratorException(string message, Exception? innerException = null) : Exception(message, innerException);
