using Npgsql;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Direct SQL for what the Api does not show.</summary>
internal static class Database
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public static async Task<T> ScalarAsync<T>(string connectionString, string sql)
    {
        await using var connection = await OpenAsync(connectionString);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(CancellationToken))!;
    }

    public static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = await OpenAsync(connectionString);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(CancellationToken);
    }

    /// <summary>Not pooled, so disposing it ends the session and frees its locks.</summary>
    public static async Task<NpgsqlConnection> OpenAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString + ";Pooling=false");
        await connection.OpenAsync(CancellationToken);
        return connection;
    }

    /// <summary>Runs the requests while a test session holds an advisory lock, and frees it once all of them wait for it.</summary>
    public static async Task<T[]> RaceAsync<T>(string connectionString, long lockKey, params Func<Task<T>>[] requests)
    {
        await using var holder = await HoldAsync(connectionString, lockKey);
        var running = await StartAsync(connectionString, requests);
        await holder.DisposeAsync();
        return await Task.WhenAll(running);
    }

    /// <summary>
    /// Both requests wait for the advisory lock, and PostgreSQL gives it to them in this order: what the second one read before is old
    /// by then.
    /// </summary>
    public static async Task<(T First, T Second)> InOrderAsync<T>(
        string connectionString, long lockKey, Func<Task<T>> first, Func<Task<T>> second)
    {
        await using var holder = await HoldAsync(connectionString, lockKey);
        var one = await StartAsync(connectionString, [first]);
        var two = await StartAsync(connectionString, [second], alreadyWaiting: 1);
        await holder.DisposeAsync();
        return (await one[0], await two[0]);
    }

    /// <summary>Runs <paramref name="other"/> to its end while <paramref name="held"/> waits for the advisory lock.</summary>
    public static async Task<(T Held, T Other)> WhileHeldAsync<T>(
        string connectionString, long lockKey, Func<Task<T>> held, Func<Task<T>> other)
    {
        await using var holder = await HoldAsync(connectionString, lockKey);
        var running = await StartAsync(connectionString, [held]);
        var answer = await other();
        Assert.False(running[0].IsCompleted);
        await holder.DisposeAsync();
        return (await running[0], answer);
    }

    private static async Task<NpgsqlConnection> HoldAsync(string connectionString, long lockKey)
    {
        var holder = await OpenAsync(connectionString);
        await using var take = new NpgsqlCommand($"SELECT pg_advisory_lock({lockKey})", holder);
        await take.ExecuteNonQueryAsync(CancellationToken);
        return holder;
    }

    /// <summary>Returns once every request waits for the lock.</summary>
    private static async Task<Task<T>[]> StartAsync<T>(
        string connectionString, Func<Task<T>>[] requests, int alreadyWaiting = 0)
    {
        var running = requests.Select(request => Task.Run(request, CancellationToken)).ToArray();
        while (await ScalarAsync<long>(connectionString,
            "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted "
            + "AND database = (SELECT oid FROM pg_database WHERE datname = current_database())") < alreadyWaiting + requests.Length)
        {
            Assert.DoesNotContain(running, task => task.IsCompleted);
            await Task.Delay(50, CancellationToken);
        }

        return running;
    }
}
