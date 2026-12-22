using Umbraco.Cms.Infrastructure.Persistence.FaultHandling;

namespace Our.Umbraco.PostgreSql.FaultHandling.Strategies;

/// <summary>
///     Determines whether a failed PostgreSQL operation is worth repeating.
/// </summary>
/// <remarks>
///     No error is reported as transient. An error inside a transaction aborts that transaction, so repeating the
///     failed statement on the same connection can only fail again.
/// </remarks>
public class NetworkConnectivityErrorDetectionStrategy : ITransientErrorDetectionStrategy
{
    /// <inheritdoc />
    public bool IsTransient(Exception? ex) => false;
}
