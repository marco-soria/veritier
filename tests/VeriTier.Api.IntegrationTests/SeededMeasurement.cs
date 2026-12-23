using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Npgsql;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// Times on a seeded database, for baseline section 5 and VT-R-014. Not a check, so a normal run leaves it out:
/// <c>dotnet test --project tests/VeriTier.Api.IntegrationTests -c Release --explicit only --output Detailed</c>.
/// </summary>
public sealed class SeededMeasurement(PostgresFixture postgres, ITestOutputHelper output)
{
    private const string Files = "/api/v1/customer-files";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task SeededDatabase_ListAndWrites_Percentiles()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(connection, settings: new() { ["RateLimiting:SignedInPerMinute"] = "1000000" });
        factory.UseKestrel(0);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst", "Admin"]));
        using (var published = await client.PostAsJsonAsync("/api/v1/screening-lists", new { edition = "2026-12" }, _cancellationToken))
        {
            Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        }

        await using var log = new StringWriter();
        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, dryRun: false, log));
        output.WriteLine(log.ToString());

        foreach (var query in new[] { "", "?status=Draft", "?status=Submitted", "?tier=Simplified", "?tier=Standard", "?tier=Enhanced", "?status=Submitted&tier=Enhanced" })
        {
            await MeasureAsync("warm-up", 50, 1, _ => client.GetAsync(new Uri(Files + query, UriKind.Relative), _cancellationToken), HttpStatusCode.OK);
            await MeasureAsync($"list {query}", 500, 1, _ => client.GetAsync(new Uri(Files + query, UriKind.Relative), _cancellationToken), HttpStatusCode.OK);
        }

        foreach (var atOnce in new[] { 1, 10 })
        {
            await MeasureAsync(
                $"create, {atOnce} at once",
                300,
                atOnce,
                index => client.PostAsJsonAsync(Files, SyntheticFile.Body($"ZZ{atOnce:00}{index:000000}"), _cancellationToken),
                HttpStatusCode.Created);
        }

        NpgsqlConnection.ClearAllPools();
    }

    private async Task MeasureAsync(
        string what, int count, int atOnce, Func<int, Task<HttpResponseMessage>> send, HttpStatusCode expected)
    {
        var times = new double[count];
        await Parallel.ForAsync(0, count, new ParallelOptions { MaxDegreeOfParallelism = atOnce }, async (index, _) =>
        {
            var started = Stopwatch.GetTimestamp();
            using var response = await send(index);
            await response.Content.ReadAsByteArrayAsync(_cancellationToken);
            times[index] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            Assert.Equal(expected, response.StatusCode);
        });
        Array.Sort(times);
        output.WriteLine($"{what}: p50 {times[count / 2]:0.0} ms, p95 {times[count * 95 / 100]:0.0} ms, max {times[^1]:0.0} ms, n {count}");
    }
}
