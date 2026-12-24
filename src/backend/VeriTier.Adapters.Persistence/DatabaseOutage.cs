using System.Net.Sockets;
using Npgsql;

namespace VeriTier.Adapters.Persistence;

public enum OutageReason
{
    CouldNotConnect,
    ConnectionLost,

    /// <summary>Also a command that is slow by our own fault, which only the log can tell.</summary>
    CommandTookTooLong,
}

/// <summary>
/// The only place that says whether a failure means that the database cannot be reached now. It looks at types and SQLSTATEs, never at a
/// text. Everything else is a fault: a wrong password, a missing database, a full disk, a deadlock or a broken rule.
/// </summary>
public static class DatabaseOutage
{
    /// <summary>A timeout looks the same while connecting and during a command, so <see cref="FailureInterceptor"/> marks the first.</summary>
    internal const string WhileConnecting = "VeriTier.WhileConnecting";

    /// <returns>Null for a fault.</returns>
    public static OutageReason? Find(Exception exception)
    {
        // Who cancels a request also gets a PostgresException inside. That is no outage.
        for (var current = exception; current is not null and not OperationCanceledException; current = current.InnerException)
        {
            if (current is NpgsqlException database)
            {
                return Find(database);
            }
        }

        return null;
    }

    private static OutageReason? Find(NpgsqlException exception) => exception switch
    {
        PostgresException postgres => postgres.SqlState switch
        {
            PostgresErrorCodes.CannotConnectNow or PostgresErrorCodes.TooManyConnections => OutageReason.CouldNotConnect,
            PostgresErrorCodes.AdminShutdown or PostgresErrorCodes.CrashShutdown => OutageReason.ConnectionLost,
            PostgresErrorCodes.QueryCanceled => OutageReason.CommandTookTooLong,
            // The class of connection exceptions.
            ['0', '8', ..] => OutageReason.ConnectionLost,
            _ => null,
        },
        { InnerException: SocketException } => OutageReason.CouldNotConnect,
        { InnerException: TimeoutException or IOException } when exception.Data.Contains(WhileConnecting) => OutageReason.CouldNotConnect,
        { InnerException: TimeoutException } => OutageReason.CommandTookTooLong,
        { InnerException: IOException } => OutageReason.ConnectionLost,
        _ => null,
    };
}
