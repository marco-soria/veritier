using System.Net.Sockets;
using System.Security.Authentication;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using VeriTier.Adapters.Persistence;

namespace VeriTier.UnitTests;

/// <summary>The table of ADR-0026. The integration tests get the same exceptions from a real server.</summary>
public sealed class DatabaseOutageTests
{
    public static TheoryData<string, OutageReason?> SqlStates => new()
    {
        { "57P03", OutageReason.CouldNotConnect }, // starting, stopping or recovering
        { "53300", OutageReason.CouldNotConnect }, // too many connections
        { "57P01", OutageReason.ConnectionLost }, // ended by an administrator
        { "57P02", OutageReason.ConnectionLost }, // another process crashed
        { "08006", OutageReason.ConnectionLost },
        { "57014", OutageReason.CommandTookTooLong }, // statement_timeout
        { "28P01", null }, // wrong password
        { "3D000", null }, // no such database
        { "57P04", null }, // the database was dropped
        { "53100", null }, // disk full
        { "23505", null }, // unique violation
        { "40001", null }, // serialization failure
        { "40P01", null }, // deadlock
        { "42P01", null }, // no such table
    };

    public static TheoryData<string, Exception, OutageReason?> Others => new()
    {
        { "refused", new NpgsqlException("synthetic", new SocketException((int)SocketError.ConnectionRefused)), OutageReason.CouldNotConnect },
        { "unknown host", new NpgsqlException("synthetic", new SocketException((int)SocketError.HostNotFound)), OutageReason.CouldNotConnect },
        { "cut", new NpgsqlException("synthetic", new IOException("synthetic", new SocketException())), OutageReason.ConnectionLost },
        { "closed", new NpgsqlException("synthetic", new EndOfStreamException()), OutageReason.ConnectionLost },
        { "slow", new NpgsqlException("synthetic", new TimeoutException()), OutageReason.CommandTookTooLong },
        { "certificate", new NpgsqlException("synthetic", new AuthenticationException()), null },
        { "no cause", new NpgsqlException("synthetic"), null },
        // A bug that carries the words of an outage.
        { "text", new InvalidOperationException("Failed to connect to the database"), null },
        { "not the database", new TimeoutException(), null },
        { "not the database either", new IOException("synthetic", new SocketException()), null },
        { "caller left", new OperationCanceledException("synthetic", Postgres("57014")), null },
    };

    [Theory]
    [MemberData(nameof(SqlStates))]
    public void Find_SqlState_IsAnOutageOrAFault(string state, OutageReason? expected)
    {
        Assert.Equal(expected, DatabaseOutage.Find(Postgres(state)));
        // As EF Core wraps it, in a commit and in a query.
        Assert.Equal(expected, DatabaseOutage.Find(new DbUpdateException("synthetic", Postgres(state))));
        Assert.Equal(expected, DatabaseOutage.Find(new InvalidOperationException("synthetic", Postgres(state))));
    }

    [Theory]
    [MemberData(nameof(Others))]
    public void Find_OtherException_IsAnOutageOrAFault(string name, Exception exception, OutageReason? expected)
    {
        Assert.NotEmpty(name);
        Assert.Equal(expected, DatabaseOutage.Find(exception));
    }

    private static PostgresException Postgres(string state) => new("synthetic", "FATAL", "FATAL", state);
}
