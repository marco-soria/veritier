using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace VeriTier.Adapters.Persistence;

public static class DatabaseMigration
{
    /// <summary>Shared by every instance ("VTMIGRAT" as bytes).</summary>
    public const long AdvisoryLockKey = 0x56544D4947524154;

    public static readonly TimeSpan DefaultLockWait = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Applies pending migrations under a session-level advisory lock, so instances that start together take turns
    /// (ADR-0002). Fails when the lock is not free within <paramref name="lockWait"/> (60 seconds by default).
    /// </summary>
    public static async Task MigrateDatabaseAsync(
        this IServiceProvider services, CancellationToken cancellationToken, TimeSpan? lockWait = null)
    {
        await using var connection = await services.GetRequiredService<NpgsqlDataSource>()
            .OpenConnectionAsync(cancellationToken);
        await TakeLockAsync(connection, lockWait ?? DefaultLockWait, cancellationToken);
        try
        {
            await using var scope = services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<VeriTierDbContext>().Database.MigrateAsync(cancellationToken);
        }
        finally
        {
            // Not cancellable: the lock must go back even when the start is aborted.
            await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock($1)", connection);
            unlock.Parameters.Add(new NpgsqlParameter<long> { TypedValue = AdvisoryLockKey });
            await unlock.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static async Task TakeLockAsync(NpgsqlConnection connection, TimeSpan wait, CancellationToken cancellationToken)
    {
        await using var limit = new NpgsqlCommand("SELECT set_config('lock_timeout', $1, false)", connection);
        limit.Parameters.Add(new NpgsqlParameter<string> { TypedValue = $"{(long)wait.TotalMilliseconds}ms" });
        await limit.ExecuteNonQueryAsync(cancellationToken);

        // lock_timeout bounds this command alone; Npgsql's 30-second command timeout would end the wait early.
        await using var acquire = new NpgsqlCommand("SELECT pg_advisory_lock($1)", connection) { CommandTimeout = 0 };
        acquire.Parameters.Add(new NpgsqlParameter<long> { TypedValue = AdvisoryLockKey });
        try
        {
            await acquire.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            throw new TimeoutException(
                $"The database migration lock was not free within {wait.TotalSeconds:0.#} seconds.", exception);
        }
    }
}
