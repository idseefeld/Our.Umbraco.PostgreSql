using Npgsql;
using System;
using Umbraco.Cms.Infrastructure.Persistence.FaultHandling;

namespace Our.Umbraco.PostgreSql.FaultHandling.Strategies;

/// <summary>
///     Implements a strategy that detects network connectivity errors such as host not found.
/// </summary>
public class NetworkConnectivityErrorDetectionStrategy : ITransientErrorDetectionStrategy
{
    // TODO: detect connection failures and transient SQLSTATEs (08xxx, 57P01, 53300).
    public bool IsTransient(Exception? ex) => false;
}
