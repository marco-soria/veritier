using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using VeriTier.Adapters.Persistence;
using VeriTier.Application.Retention;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// The numbers of ADR-0022: 20,000 files with a true trail, 5,000 of them due, erased with the cleanup and without it. It runs like
/// <see cref="SeededMeasurement"/> and needs some minutes, most of them to write the files through the api.
/// </summary>
public sealed class RetentionMeasurement(PostgresFixture postgres, ITestOutputHelper output)
{
    private const int DueClosed = 3000;
    private const int DueWithHit = 200;
    private const int DueDrafts = 1800;
    private const int Recent = 15000;

    [Fact(Explicit = true)]
    public async Task TwentyThousandFiles_FiveThousandDue_TimesWithAndWithoutTheCleanup()
    {
        var source = await postgres.CreateDatabaseAsync();
        DateTimeOffset now;
        await using (var world = new RetentionWorld(source))
        {
            await world.PublishAsync("first");
            await InParallelAsync(DueWithHit, async index =>
                await RetentionWorld.CloseAsync(world.Analyst, await world.ApprovedWithHitAsync($"HH{index:000000}"), 3));
            await InParallelAsync(DueClosed, async index =>
            {
                var file = await world.CreateAsync(number: $"CC{index:000000}");
                await world.SubmitAsync(file, 1);
                await world.DecideAsync(file, 2, "Approve");
                await RetentionWorld.CloseAsync(world.Analyst, file, 3);
            });
            await InParallelAsync(DueDrafts, async index => await world.CreateAsync(number: $"DD{index:000000}"));
            world.Clock.Advance(TimeSpan.FromDays(31));
            await InParallelAsync(Recent, async index =>
            {
                var file = await world.CreateAsync(number: $"RR{index:000000}");
                if (index % 3 == 0)
                {
                    await world.SubmitAsync(file, 1);
                }
            });
            now = world.Clock.GetUtcNow();
        }

        await Database.ExecuteAsync(source, "VACUUM ANALYZE");
        NpgsqlConnection.ClearAllPools();
        await MeasureAsync("with VACUUM", source, now, null);
        await MeasureAsync("without VACUUM", source, now, services => services.Replace(ServiceDescriptor.Singleton<IErasedDataCleaner, NoCleaner>()));
    }

    private async Task MeasureAsync(string what, string source, DateTimeOffset now, Action<IServiceCollection>? change)
    {
        var database = await CopyAsync(source);
        var locks = new SeededMeasurement.LockTimes();
        await using var world = new RetentionWorld(database, services =>
        {
            services.ConfigureDbContext<VeriTierDbContext>(options => options.AddInterceptors(locks));
            change?.Invoke(services);
        });
        world.Clock.SetUtcNow(now);
        output.WriteLine($"== {what}: {await SizeAsync(database)}");
        await ListsAsync(world, "before");
        locks.Times.Clear();

        var times = new List<double>();
        var (erased, refused) = (0, 0);
        var started = Stopwatch.GetTimestamp();
        string? after = null;
        do
        {
            JsonObject answer = null!;
            times.Add(await TimeAsync(async () => answer = await RetentionWorld.PostAsync(world.Admin, "/api/v1/retention/erasures", new { after })));
            erased += (int)answer["erased"]!;
            refused += answer["refused"]!.AsArray().Count;
            after = (string?)answer["next"];
        }
        while (after is not null);

        output.WriteLine($"whole run {Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s, {times.Count} requests, erased {erased}, refused {refused}");
        Write($"one request of {EraseCustomerFiles.FilesPerRequest} files", times);
        Write("lock held by one commit", locks.Times);
        output.WriteLine($"after: {await SizeAsync(database)}");
        await ListsAsync(world, "after");
        var checks = new List<double>();
        for (var index = 0; index < 3; index++)
        {
            checks.Add(await TimeAsync(world.CleanAsync));
        }

        Write("audit check, clean", checks);
        Assert.Equal((DueClosed + DueWithHit + DueDrafts, 0), (erased, refused));
        NpgsqlConnection.ClearAllPools();
    }

    private async Task ListsAsync(RetentionWorld world, string when)
    {
        foreach (var path in new[]
        {
            "/api/v1/customer-files", "/api/v1/customer-files?status=Erased", "/api/v1/cases", "/api/v1/decisions", "/api/v1/decisions?state=Approved",
            "/api/v1/reviews", "/api/v1/retention",
        })
        {
            var times = new List<double>();
            for (var index = 0; index < 60; index++)
            {
                var time = await TimeAsync(() => AuditScene.SendAsync(world.Admin, HttpMethod.Get, path, null, 200));
                if (index >= 10)
                {
                    times.Add(time);
                }
            }

            Write($"{when}: {path}", times);
        }
    }

    private async Task<string> CopyAsync(string source)
    {
        var name = $"veritier_{Guid.NewGuid():N}";
        await Database.ExecuteAsync(postgres.ConnectionString, $"CREATE DATABASE {name} TEMPLATE {new NpgsqlConnectionStringBuilder(source).Database}");
        return new NpgsqlConnectionStringBuilder(source) { Database = name }.ConnectionString;
    }

    private static Task<string> SizeAsync(string database) => Database.ScalarAsync<string>(database, """
        SELECT (SELECT count(*) FROM customer_files) || ' files, ' || pg_size_pretty(pg_database_size(current_database())) || ', '
            || (SELECT sum(n_dead_tup) FROM pg_stat_user_tables) || ' dead rows'
        """);

    private static Task InParallelAsync(int count, Func<int, Task> action) => Parallel.ForAsync(
        0, count, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = TestContext.Current.CancellationToken },
        async (index, _) => await action(index));

    private static async Task<double> TimeAsync(Func<Task> action)
    {
        var started = Stopwatch.GetTimestamp();
        await action();
        return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    private void Write(string what, IEnumerable<double> all)
    {
        var times = all.Order().ToArray();
        output.WriteLine($"{what}: p50 {times[times.Length / 2]:0.0} ms, p95 {times[times.Length * 95 / 100]:0.0} ms, max {times[^1]:0.0} ms, n {times.Length}");
    }

    private sealed class NoCleaner : IErasedDataCleaner
    {
        public Task<bool> IsPendingAsync(CancellationToken cancellationToken) => Task.FromResult(false);

        public Task CleanIfPendingAsync(bool hasErased) => Task.CompletedTask;
    }
}
