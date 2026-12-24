using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using VeriTier.Adapters.Persistence;

namespace VeriTier.Api.IntegrationTests;

public sealed class MigrationTests(PostgresFixture postgres)
{
    private const string History = "\"__EFMigrationsHistory\"";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task MigrateDatabase_NewDatabase_CreatesHistoryWithSnakeCaseColumnsInPublic()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var services = Services(connectionString);

        await services.MigrateDatabaseAsync(_cancellationToken);

        Assert.Equal("migration_id,product_version", await ScalarAsync<string>(connectionString,
            "SELECT string_agg(column_name, ',' ORDER BY column_name) FROM information_schema.columns "
            + "WHERE table_schema = 'public' AND table_name ILIKE '%migrations%history'"));
    }

    [Fact]
    public async Task MigrateDatabase_SecondStart_ChangesNothing()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var services = Services(connectionString);
        await services.MigrateDatabaseAsync(_cancellationToken);
        var before = await HistoryRowsAsync(connectionString);

        await services.MigrateDatabaseAsync(_cancellationToken);

        Assert.Equal(before, await HistoryRowsAsync(connectionString));
        Assert.Contains("InitialCreate", before, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MigrateDatabase_OnlyInitialCreateApplied_AddsTheRest()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var services = Services(connectionString);
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<VeriTierDbContext>().Database.MigrateAsync(
                "InitialCreate", _cancellationToken);
        }

        Assert.EndsWith("_InitialCreate", await HistoryRowsAsync(connectionString), StringComparison.Ordinal);

        await services.MigrateDatabaseAsync(_cancellationToken);

        Assert.EndsWith("_FileErasures", await HistoryRowsAsync(connectionString), StringComparison.Ordinal);
        Assert.Equal(
            "audit_entries,customer_file_decisions,customer_file_preparers,customer_files,file_closures,file_comparison_hits,file_comparisons,file_erasures,file_reviews,"
            + "review_case_findings,review_cases,risk_assessments,risk_contributions,screening_entries,screening_lists,screening_run_hits,screening_runs",
            await ScalarAsync<string>(connectionString,
            "SELECT string_agg(tablename, ',' ORDER BY tablename) FROM pg_tables "
            + "WHERE schemaname = 'public' AND tablename NOT LIKE '%Migrations%'"));
    }

    [Fact]
    public async Task MigrateDatabase_TwoStartsTogether_BothSucceedAndReleaseTheLock()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var first = Services(connectionString);
        await using var second = Services(connectionString);

        await Task.WhenAll(
            Task.Run(() => first.MigrateDatabaseAsync(_cancellationToken), _cancellationToken),
            Task.Run(() => second.MigrateDatabaseAsync(_cancellationToken), _cancellationToken));

        Assert.True(await ScalarAsync<bool>(
            connectionString, $"SELECT pg_try_advisory_lock({DatabaseMigration.AdvisoryLockKey})"));
    }

    [Fact]
    public async Task MigrateDatabase_LockHeldThenReleased_WaitsAndSucceeds()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var services = Services(connectionString);
        await using var holder = await HoldLockAsync(connectionString);

        var migration = services.MigrateDatabaseAsync(_cancellationToken, TimeSpan.FromSeconds(30));
        await WaitForBlockedSessionAsync(connectionString);
        Assert.False(migration.IsCompleted);
        await holder.DisposeAsync();

        await migration;
        Assert.Contains("InitialCreate", await HistoryRowsAsync(connectionString), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MigrateDatabase_LockHeldPastTheLimit_FailsWithoutMigrating()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var services = Services(connectionString);
        await using var holder = await HoldLockAsync(connectionString);

        await Assert.ThrowsAsync<TimeoutException>(
            () => services.MigrateDatabaseAsync(_cancellationToken, TimeSpan.FromMilliseconds(300)));

        Assert.True(await ScalarAsync<bool>(connectionString, $"SELECT to_regclass('{History}') IS NULL"));
    }

    [Fact]
    public async Task MigrateDatabase_WaitLongerThanTheCommandTimeout_KeepsWaiting()
    {
        // Command Timeout stands in for Npgsql's default 30 seconds, which must not cut the 60-second wait short.
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var services = Services(connectionString + ";Command Timeout=1");
        await using var holder = await HoldLockAsync(connectionString);
        var started = Stopwatch.StartNew();

        await Assert.ThrowsAsync<TimeoutException>(
            () => services.MigrateDatabaseAsync(_cancellationToken, TimeSpan.FromSeconds(3)));

        Assert.True(started.Elapsed >= TimeSpan.FromSeconds(2.9), $"Gave up after {started.Elapsed}.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("Host=db;Password=part;synthetic-secret=1")]
    public void AddPersistence_UnusableConnectionString_NamesTheKeyNotTheValue(string? connectionString)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Services(connectionString));

        Assert.Contains("ConnectionStrings:veritier", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic-secret", exception.ToString(), StringComparison.Ordinal);
    }

    private static ServiceProvider Services(string? connectionString) =>
        new ServiceCollection().AddLogging().AddPersistence(connectionString).BuildServiceProvider();

    private Task<string> HistoryRowsAsync(string connectionString) =>
        ScalarAsync<string>(connectionString, $"SELECT string_agg(migration_id, ',' ORDER BY migration_id) FROM {History}");

    private async Task<NpgsqlConnection> HoldLockAsync(string connectionString)
    {
        // Not pooled, so disposing it ends the session and frees the lock.
        var holder = new NpgsqlConnection(connectionString + ";Pooling=false");
        await holder.OpenAsync(_cancellationToken);
        await using var take = new NpgsqlCommand($"SELECT pg_advisory_lock({DatabaseMigration.AdvisoryLockKey})", holder);
        await take.ExecuteNonQueryAsync(_cancellationToken);
        return holder;
    }

    private async Task WaitForBlockedSessionAsync(string connectionString)
    {
        while (!await ScalarAsync<bool>(connectionString,
            "SELECT EXISTS (SELECT 1 FROM pg_locks WHERE locktype = 'advisory' AND NOT granted "
            + "AND database = (SELECT oid FROM pg_database WHERE datname = current_database()))"))
        {
            await Task.Delay(50, _cancellationToken);
        }
    }

    private async Task<T> ScalarAsync<T>(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString + ";Pooling=false");
        await connection.OpenAsync(_cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(_cancellationToken))!;
    }
}
