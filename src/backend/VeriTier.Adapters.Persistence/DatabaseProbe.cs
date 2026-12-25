using Npgsql;

namespace VeriTier.Adapters.Persistence;

/// <summary>
/// For <c>/health</c>, which everybody can call without a limit. Whoever asks while an attempt runs gets its answer, so there is never more
/// than one connection for it.
/// </summary>
internal sealed class DatabaseProbe(string connectionString)
{
    /// <summary>At most, and outside the pool: a full pool does not make <c>/health</c> wait.</summary>
    public const int Connections = 1;

    /// <summary>Whoever asks does not wait for a database that hangs, whatever the connection string says.</summary>
    private const int ConnectSeconds = 3;

    private readonly string _connectionString =
        new NpgsqlConnectionStringBuilder(connectionString) { Timeout = ConnectSeconds, Pooling = false }.ConnectionString;

    private readonly Lock _gate = new();
    private Task<bool> _attempt = Task.FromResult(false);

    // Not cancellable: the attempt belongs to everybody who waits for it, and it is short.
    public Task<bool> CanConnectAsync()
    {
        lock (_gate)
        {
            return _attempt.IsCompleted ? _attempt = ConnectAsync() : _attempt;
        }
    }

    private async Task<bool> ConnectAsync()
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        try
        {
            await connection.OpenAsync(CancellationToken.None);
            return true;
        }
        catch (NpgsqlException)
        {
            return false;
        }
    }
}
