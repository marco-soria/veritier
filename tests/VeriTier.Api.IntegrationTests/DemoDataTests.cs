using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using VeriTier.Adapters.DemoData;
using VeriTier.Application.Screening;

namespace VeriTier.Api.IntegrationTests;

/// <summary>The command <c>seed</c> on PostgreSQL. Every test has its own database.</summary>
public sealed class DemoDataTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Files = "/api/v1/customer-files";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private string _database = null!;
    private ApiFactory _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CreateDatabaseAsync();
        _factory = new ApiFactory(_database);
        _client = _factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst", "Admin"]));
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Seed_WithoutAList_IsRefusedAndWritesNothing()
    {
        foreach (var dryRun in new[] { true, false })
        {
            var (exitCode, output) = await SeedAsync(dryRun);

            Assert.Equal(1, exitCode);
            Assert.StartsWith("Refused: no screening list is published.", output, StringComparison.Ordinal);
        }

        Assert.Equal("0,0,0", await CountsAsync());
    }

    [Fact]
    public async Task Seed_DryRunFirstAndSecondRun_CreateEverythingOnce()
    {
        await PublishAsync();

        var (exitCode, output) = await SeedAsync(dryRun: true);
        Assert.Equal(0, exitCode);
        AssertLines(output, "Skipped, already there: 0", "To create: 200", "To submit: 180", "Result: ready");
        Assert.Equal("0,0,1", await CountsAsync());

        var before = DateTimeOffset.UtcNow;
        (exitCode, output) = await SeedAsync();
        Assert.Equal(0, exitCode);
        AssertLines(output, "Created: 200", "Submitted: 180", "Files with a case: 70", "Planted hits found: 40 of 40",
            "Unplanned hits: 0; planted files that also hit another entry: 8", "Result: complete");
        Assert.Equal("200,180,451", await CountsAsync());
        Assert.Equal(
            "00000000-0000-4000-8000-0000000000d1:200,00000000-0000-4000-8000-0000000000d2:180",
            await Database.ScalarAsync<string>(_database, """
                SELECT string_agg(user_id || ':' || files, ',' ORDER BY user_id)
                FROM (SELECT user_id, count(*) AS files FROM customer_file_preparers GROUP BY user_id) AS preparers
                """));
        // Real times: nothing is dated before the run.
        Assert.True(await Database.ScalarAsync<DateTime>(
            _database, "SELECT min(time) FROM audit_entries WHERE entity_type = 'CustomerFile'") >= before.UtcDateTime.AddMilliseconds(-1));

        var tiers = Assert.Single(output.Split('\n'), line => line.StartsWith("Tiers:", StringComparison.Ordinal));
        (exitCode, output) = await SeedAsync();
        Assert.Equal(0, exitCode);
        AssertLines(output, "Skipped, already there: 200", "Created: 0", "Submitted: 0", "Planted hits found: 40 of 40", tiers.Trim());
        Assert.Equal("200,180,451", await CountsAsync());
    }

    /// <summary>The plan is of the oldest version, so another publication neither adds nor misses a customer.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Seed_WithTwoEditions_HasTheSameCustomersAndASecondRunAddsNothing(bool seedBetween)
    {
        await PublishAsync();
        if (seedBetween)
        {
            await SeedAsync();
        }

        await PublishAsync("2026-12-24");
        var (exitCode, output) = await SeedAsync();

        Assert.Equal(0, exitCode);
        AssertLines(output, $"Created: {(seedBetween ? 0 : 200)}", "Planted hits found: 40 of 40", "Result: complete",
            "Screening list version 1, edition 2026-12.", "The active list is version 2, edition 2026-12-24. The plan is of the oldest one.");
        var counts = await CountsAsync();
        Assert.StartsWith("200,180,", counts, StringComparison.Ordinal);
        Assert.Equal(200, await Database.ScalarAsync<long>(_database, "SELECT count(DISTINCT document_fingerprint) FROM customer_files"));

        (exitCode, output) = await SeedAsync();
        Assert.Equal(0, exitCode);
        AssertLines(output, "Skipped, already there: 200", "Created: 0", "Submitted: 0", "Planted hits found: 40 of 40", "Result: complete");
        Assert.Equal(counts, await CountsAsync());
    }

    [Fact]
    public async Task Seed_StoppedBetweenCreatingAndSubmitting_IsCompletedByTheNextRun()
    {
        await PublishAsync();
        await Database.ExecuteAsync(_database, """
            ALTER TABLE audit_entries ADD CONSTRAINT synthetic_failure CHECK (action <> 'CustomerFileSubmitted' OR sequence < 60)
            """);

        var (exitCode, output) = await SeedAsync();

        Assert.Equal(1, exitCode);
        AssertLines(output, "Stopped by an unexpected DbUpdateException. Run it again to complete it.");
        var counts = (await CountsAsync()).Split(',').Select(int.Parse).ToArray();
        Assert.InRange(counts[0], 25, 60);
        Assert.InRange(counts[1], 15, counts[0] - 1);
        await Database.ExecuteAsync(_database, "ALTER TABLE audit_entries DROP CONSTRAINT synthetic_failure");

        (exitCode, output) = await SeedAsync(dryRun: true);
        Assert.Equal(0, exitCode);
        AssertLines(
            output, $"Skipped, already there: {counts[0]}", $"To create: {200 - counts[0]}", $"To submit: {180 - counts[1]}");
        (exitCode, output) = await SeedAsync();
        Assert.Equal(0, exitCode);
        AssertLines(output, $"Submitted: {180 - counts[1]}", "Planted hits found: 40 of 40", "Result: complete");
        Assert.Equal("200,180,451", await CountsAsync());
    }

    [Fact]
    public async Task Seed_DocumentOfARealUser_IsLeftAloneAndReported()
    {
        await PublishAsync();
        var customers = await CustomersAsync();
        var submitted = await CreateAsync(customers.First(customer => customer.IsSubmitted));
        var draft = await CreateAsync(customers.First(customer => !customer.IsSubmitted));

        var (exitCode, output) = await SeedAsync();

        Assert.Equal(1, exitCode);
        AssertLines(
            output,
            $"Left alone, a draft that is not as it was seeded: file {submitted}",
            $"Left alone, a draft that is not as it was seeded: file {draft}",
            "Created: 198",
            "Submitted: 179",
            "Result: INCOMPLETE");
        Assert.Equal("2:Draft:1:Zyxwina", await Database.ScalarAsync<string>(_database, $"""
            SELECT concat_ws(':', count(*), min(status), max(version), min(given_name)) FROM customer_files
            WHERE id IN ('{submitted}', '{draft}')
            """));
    }

    [Fact]
    public async Task Seed_AfterSomebodyFinishedADraft_IsStillComplete()
    {
        await PublishAsync();
        await SeedAsync();
        var page = await _client.GetFromJsonAsync<JsonObject>($"{Files}?status=Draft", _cancellationToken);
        var ids = page!["items"]!.AsArray().Select(item => (Guid)item!["id"]!).ToArray();
        Assert.Equal(20, ids.Length);
        var edited = await _client.GetFromJsonAsync<JsonObject>($"{Files}/{ids[0]}", _cancellationToken);
        edited!["occupation"] = "Retired";
        edited["givenName"] = "Zyxwina";
        using (var response = await _client.PutAsJsonAsync($"{Files}/{ids[0]}", edited, _cancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var response = await _client.PostAsJsonAsync($"{Files}/{ids[1]}/submission", new { version = 1 }, _cancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var (exitCode, output) = await SeedAsync();

        Assert.Equal(0, exitCode);
        AssertLines(output, "Created: 0", "Submitted: 0", "Result: complete");
        Assert.Equal("200,181,453", await CountsAsync());
    }

    private static void AssertLines(string output, params string[] expected)
    {
        var lines = output.Split('\n').Select(line => line.Trim()).ToArray();
        Assert.All(expected, line => Assert.Contains(line, lines));
    }

    private async Task<(int ExitCode, string Output)> SeedAsync(bool dryRun = false)
    {
        await using var output = new StringWriter();
        var exitCode = await SeedCommand.RunAsync(_factory.Services, dryRun, output);
        TestContext.Current.TestOutputHelper?.WriteLine(output.ToString());
        return (exitCode, output.ToString());
    }

    private async Task PublishAsync(string edition = "2026-12")
    {
        using var response = await _client.PostAsJsonAsync("/api/v1/screening-lists", new { edition }, _cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private async Task<IReadOnlyList<DemoCustomer>> CustomersAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<IScreeningListQueries>();
        var list = (await queries.ListAsync(_cancellationToken))[^1];
        return DemoCustomers.Create(await queries.ListEntriesAsync(list.Id, null, int.MaxValue, _cancellationToken));
    }

    /// <summary>Somebody's own file, with the document of a demo customer.</summary>
    private async Task<Guid> CreateAsync(DemoCustomer customer)
    {
        var body = SyntheticFile.Body(customer.Input.DocumentNumber);
        body["documentType"] = customer.Input.DocumentType;
        body["documentIssuingCountry"] = customer.Input.DocumentIssuingCountry;
        using var response = await _client.PostAsJsonAsync(Files, body, _cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (Guid)(await response.Content.ReadFromJsonAsync<JsonObject>(_cancellationToken))!["id"]!;
    }

    /// <summary>Files, submitted ones and audit entries.</summary>
    private Task<string> CountsAsync() => Database.ScalarAsync<string>(_database, """
        SELECT concat_ws(',', (SELECT count(*) FROM customer_files), (SELECT count(*) FROM customer_files WHERE status = 'Submitted'),
            (SELECT count(*) FROM audit_entries))
        """);
}
