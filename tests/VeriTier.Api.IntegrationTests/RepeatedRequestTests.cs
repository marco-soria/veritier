using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// The table of ADR-0025: every request that is not a GET, sent twice without a change. Somebody does this who got no answer to the
/// first one.
/// </summary>
public sealed class RepeatedRequestTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Files = RetentionWorld.Files;
    private const string OneFile = "/api/v1/customer-files/{id}";

    private static readonly Dictionary<string, Func<RetentionWorld, Task<Sent>>> _requests = new(StringComparer.Ordinal)
    {
        ["POST /api/v1/customer-files"] = world =>
            Task.FromResult(new Sent(world.Preparer, Files, SyntheticFile.Body("ZZ90001K"))),
        [$"PUT {OneFile}"] = async world =>
        {
            var (file, version) = await world.InStateAsync("Draft");
            return new(world.Preparer, $"{Files}/{file}", SyntheticFile.Body(null, version, "Zyxwolf"));
        },
        [$"POST {OneFile}/submission"] = async world =>
        {
            var (file, version) = await world.InStateAsync("Draft");
            return new(world.Preparer, $"{Files}/{file}/submission", new { version });
        },
        [$"POST {OneFile}/decisions"] = async world =>
        {
            var (file, version) = await world.InStateAsync("Submitted");
            return new(world.Reviewer, $"{Files}/{file}/decisions", new { version, kind = "Approve" });
        },
        [$"POST {OneFile}/reviews"] = async world =>
        {
            var (file, version) = await world.InStateAsync("Approved");
            return new(world.Analyst, $"{Files}/{file}/reviews", new { version, reason = "RequestedEarly" });
        },
        [$"POST {OneFile}/closure"] = async world =>
        {
            var (file, version) = await world.InStateAsync("Approved");
            return new(world.Analyst, $"{Files}/{file}/closure", new { version, reason = "CustomerRequest" });
        },
        [$"POST {OneFile}/erasure"] = async world =>
        {
            var (file, version) = await world.InStateAsync("Draft");
            return new(world.Admin, $"{Files}/{file}/erasure", new { version });
        },
        ["POST /api/v1/cases/{id}/start"] = async world =>
            new(world.Worker, $"{AuditScene.Cases}/{await OpenCaseAsync(world)}/start", new { version = 1 }),
        ["POST /api/v1/cases/{id}/findings"] = async world =>
        {
            var path = $"{AuditScene.Cases}/{await OpenCaseAsync(world)}";
            await RetentionWorld.PostAsync(world.Worker, $"{path}/start", new { version = 1 });
            var hits = (await world.GetAsync(path))["hits"]!.AsArray();
            return new(world.Worker, $"{path}/findings", new
            {
                version = 2,
                findings = hits.Select(hit => new { reference = (string?)hit!["reference"], finding = "Unclear" }),
            });
        },
        ["POST /api/v1/screening-lists"] = world =>
            Task.FromResult(new Sent(world.Admin, "/api/v1/screening-lists", new { edition = "second" })),
        ["POST /api/v1/reviews/screening"] = async world =>
        {
            // One more than a request compares.
            for (var index = 0; index < 51; index++)
            {
                await world.InStateAsync("Approved");
            }

            await world.PublishAsync("second");
            return new(world.Analyst, "/api/v1/reviews/screening", new { listNumber = 2 });
        },
        ["POST /api/v1/retention/erasures"] = async world =>
        {
            // One more than a request erases.
            for (var index = 0; index < 26; index++)
            {
                await world.CreateAsync();
            }

            world.Clock.Advance(TimeSpan.FromDays(31));
            return new(world.Admin, "/api/v1/retention/erasures", new { });
        },
        ["POST /api/v1/customer-files/search"] = world => SearchAsync(world, Files),
        ["POST /api/v1/cases/search"] = world => SearchAsync(world, AuditScene.Cases),
        ["POST /api/v1/decisions/search"] = world => SearchAsync(world, "/api/v1/decisions"),
        ["POST /api/v1/reviews/search"] = world => SearchAsync(world, "/api/v1/reviews"),
        ["POST /api/v1/audit/check"] = world => Task.FromResult(new Sent(world.Admin, "/api/v1/audit/check", new { })),
    };

    private RetentionWorld _world = null!;

    public async ValueTask InitializeAsync()
    {
        _world = new RetentionWorld(await postgres.CreateDatabaseAsync());
        await _world.PublishAsync("first");
    }

    public ValueTask DisposeAsync() => _world.DisposeAsync();

    [Fact]
    public void Table_ComparedWithTheEndpoints_HasEveryOneThatIsNotAGet()
    {
        var endpoints = _world.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.Cast<RouteEndpoint>()
            .Select(endpoint => (Method: endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Single(), endpoint.RoutePattern.RawText))
            .Where(endpoint => endpoint.Method is not (null or "GET"))
            .Select(endpoint => $"{endpoint.Method} {endpoint.RawText!.Replace(":guid", string.Empty, StringComparison.Ordinal)}");

        Assert.Equal(endpoints.Order(StringComparer.Ordinal), _requests.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("POST /api/v1/customer-files", "duplicate_document")]
    [InlineData($"PUT {OneFile}", "stale_version")]
    [InlineData($"POST {OneFile}/submission", "stale_version")]
    [InlineData($"POST {OneFile}/decisions", "stale_version")]
    [InlineData($"POST {OneFile}/reviews", "stale_version")]
    [InlineData($"POST {OneFile}/closure", "stale_version")]
    [InlineData($"POST {OneFile}/erasure", "not_erasable")]
    [InlineData("POST /api/v1/cases/{id}/start", "stale_version")]
    [InlineData("POST /api/v1/cases/{id}/findings", "stale_version")]
    [InlineData("POST /api/v1/screening-lists", "edition_already_published")]
    public async Task Command_SentTwice_IsRefusedAndChangesNothing(string request, string code)
    {
        var sent = await _requests[request](_world);
        var first = await SendAsync(request, sent, 200, 201);
        var entries = await EntriesAsync();

        var second = await SendAsync(request, sent, 409);

        Assert.Equal(code, (string?)second["code"]);
        if (second["existingId"] is { } existing)
        {
            Assert.Equal((string?)first["id"], (string?)existing);
        }

        Assert.Equal(entries, await EntriesAsync());
        await _world.CleanAsync();
    }

    [Theory]
    [InlineData("POST /api/v1/reviews/screening", "compared", 50, "ApprovedFileScreened")]
    [InlineData("POST /api/v1/retention/erasures", "erased", 25, "CustomerFileErased")]
    public async Task Run_SentTwice_GoesOnWithTheNextFilesAndDoesNoneTwice(string request, string done, int size, string action)
    {
        var sent = await _requests[request](_world);

        var first = await SendAsync(request, sent, 200);
        var second = await SendAsync(request, sent, 200);
        var third = await SendAsync(request, sent, 200);

        Assert.Equal((size, 1, 0), ((int)first[done]!, (int)second[done]!, (int)third[done]!));
        var perFile = await Database.ScalarAsync<string>(
            _world.Database,
            $"SELECT count(*) || ' of ' || count(DISTINCT entity_id) FROM audit_entries WHERE action = '{action}'");
        Assert.Equal($"{size + 1} of {size + 1}", perFile);
        await _world.CleanAsync();
    }

    [Theory]
    [InlineData("POST /api/v1/customer-files/search")]
    [InlineData("POST /api/v1/cases/search")]
    [InlineData("POST /api/v1/decisions/search")]
    [InlineData("POST /api/v1/reviews/search")]
    [InlineData("POST /api/v1/audit/check")]
    public async Task Question_SentTwice_ChangesNothing(string request)
    {
        var sent = await _requests[request](_world);
        var entries = await EntriesAsync();

        var first = await SendAsync(request, sent, 200);
        var second = await SendAsync(request, sent, 200);

        Assert.Equal(first.ToJsonString(), second.ToJsonString());
        Assert.Equal(entries, await EntriesAsync());
    }

    /// <summary>Not safe, and ADR-0025 says so: the number of the document is the only thing that tells two customers apart.</summary>
    [Fact]
    public async Task Create_SentAgainWithAnotherNumber_MakesASecondFile()
    {
        var first = await RetentionWorld.PostAsync(_world.Preparer, Files, SyntheticFile.Body("ZZ90002K"), 201);

        var second = await RetentionWorld.PostAsync(_world.Preparer, Files, SyntheticFile.Body("ZZ90003K"), 201);

        Assert.NotEqual((string?)first["id"], (string?)second["id"]);
    }

    /// <summary>Not safe either: an erasure also removes what a second file is recognised by.</summary>
    [Fact]
    public async Task Create_SentAgainAfterTheErasureOfTheFirst_MakesASecondFile()
    {
        var body = SyntheticFile.Body("ZZ90004K");
        var first = await RetentionWorld.PostAsync(_world.Preparer, Files, body, 201);
        await RetentionWorld.PostAsync(_world.Admin, $"{Files}/{first["id"]}/erasure", new { version = 1 });

        var second = await RetentionWorld.PostAsync(_world.Preparer, Files, body, 201);

        Assert.NotEqual((string?)first["id"], (string?)second["id"]);
    }

    private static Task<Sent> SearchAsync(RetentionWorld world, string path) =>
        Task.FromResult(new Sent(world.Guest, $"{path}/search", new { text = "Quiladran" }));

    private static async Task<Guid> OpenCaseAsync(RetentionWorld world)
    {
        var file = await world.CreateAsync("Quiladran", "Wexustra");
        await world.SubmitAsync(file, 1);
        return (Guid)(await world.GetAsync($"{Files}/{file}/case"))["id"]!;
    }

    private static async Task<JsonObject> SendAsync(string request, Sent sent, params int[] expected)
    {
        using var message = new HttpRequestMessage(new HttpMethod(request.Split(' ')[0]), sent.Path) { Content = JsonContent.Create(sent.Body) };
        using var response = await sent.Client.SendAsync(message, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(expected.Contains((int)response.StatusCode), $"{request}: {response.StatusCode} {text}");
        return JsonNode.Parse(text)!.AsObject();
    }

    private Task<long> EntriesAsync() => Database.ScalarAsync<long>(_world.Database, "SELECT count(*) FROM audit_entries");

    private sealed record Sent(HttpClient Client, string Path, object Body);
}
