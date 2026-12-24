using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace VeriTier.Api.IntegrationTests;

/// <summary>A database that cannot be reached is a 503 in time, and nothing is half saved (ADR-0026).</summary>
public sealed class OutageTests(PostgresFixture postgres)
{
    private const string Files = AuditScene.Files;

    /// <summary>10 for the command and 5 for its cancelling, and what a busy machine adds.</summary>
    private static readonly TimeSpan _longest = TimeSpan.FromSeconds(18);

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Requests_ServerPausedOrStopped_Get503InTimeAndWorkAfterIt(bool isPaused)
    {
        await using var server = new PostgreSqlBuilder(PostgresFixture.Image).WithPortBinding(FreePort(), 5432).Build();
        await server.StartAsync(_cancellationToken);
        await using var factory = new ApiFactory(server.GetConnectionString());
        using var client = Client(factory);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, Files)).StatusCode);

        await (isPaused ? server.PauseAsync(_cancellationToken) : server.StopAsync(_cancellationToken));
        // The first takes the connection that is open, and the others open one.
        var answers = await Task.WhenAll(
            TimedAsync(() => GetAsync(client, Files)),
            TimedAsync(() => client.PostAsJsonAsync($"{Files}/search", new { text = "Zyx" }, _cancellationToken)),
            TimedAsync(() => client.PostAsJsonAsync(Files, SyntheticFile.Body(), _cancellationToken)));
        var health = await TimedAsync(() => GetAsync(client, "/health"));
        await (isPaused ? server.UnpauseAsync(_cancellationToken) : server.StartAsync(_cancellationToken));

        foreach (var (response, took) in answers)
        {
            await AssertUnavailableAsync(response);
            Assert.True(took < _longest, $"Answered after {took}.");
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, health.Response.StatusCode);
        // Its own 3 seconds, not the 5 of a request.
        Assert.True(health.Took < TimeSpan.FromSeconds(4.5), $"/health answered after {health.Took}.");
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{string.Join(' ', answers.Select(answer => answer.Took.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)))}, health {health.Took.TotalSeconds:0.0}");
        // Nothing of the refused request is there, or its number would be taken.
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(Files, SyntheticFile.Body(), _cancellationToken)).StatusCode);
        Assert.Empty(await AuditCheck.RunAsync(factory.Services));
    }

    [Theory]
    [InlineData(LineState.LosesCommit, 0)]
    [InlineData(LineState.LosesCommitAnswer, 1)]
    public async Task Create_ConnectionLostDuringTheCommit_HasTheFileAndItsEntryOrNeither(object state, int saved)
    {
        var database = await postgres.CreateDatabaseAsync();
        await using var line = new DatabaseLine(database);
        await using var factory = new ApiFactory(line.ConnectionString);
        using var client = Client(factory);
        line.Set((LineState)state);

        await AssertUnavailableAsync(await client.PostAsJsonAsync(Files, SyntheticFile.Body(), _cancellationToken));

        Assert.Equal(saved, await Database.ScalarAsync<long>(database, "SELECT count(*) FROM customer_files"));
        Assert.Equal(saved, await Database.ScalarAsync<long>(database, "SELECT count(*) FROM audit_entries"));
        line.Set(LineState.Open);
        var again = await client.PostAsJsonAsync(Files, SyntheticFile.Body(), _cancellationToken);
        Assert.Equal(saved == 0 ? HttpStatusCode.Created : HttpStatusCode.Conflict, again.StatusCode);
        Assert.Empty(await AuditCheck.RunAsync(factory.Services));
    }

    [Theory]
    [InlineData(LineState.Cut)]
    [InlineData(LineState.Starting)]
    public async Task Endpoints_WithoutTheDatabase_AnswerAsTheDocumentSays(object state)
    {
        await using var line = new DatabaseLine(await postgres.CreateDatabaseAsync());
        await using var factory = new ApiFactory(line.ConnectionString);
        using var client = Client(factory);
        var document = JsonNode.Parse(await File.ReadAllTextAsync(Repository.PathOf("docs", "api", "openapi.json"), _cancellationToken))!;
        var paths = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods is ["GET"])
            .Select(endpoint => endpoint.RoutePattern.RawText!.Replace(":guid", string.Empty, StringComparison.Ordinal))
            .Where(path => path.StartsWith("/api/v1/", StringComparison.Ordinal)).ToList();
        Assert.True(paths.Count > 10);
        line.Set((LineState)state);

        foreach (var path in paths)
        {
            var isDeclared = document["paths"]![path]!["get"]!["responses"]!["503"] is not null;
            using var response = await GetAsync(client, path.Replace("{id}", $"{Guid.NewGuid()}", StringComparison.Ordinal));
            Assert.True(
                response.StatusCode == (isDeclared ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK), $"{path}: {response.StatusCode}");
        }

        line.Set(LineState.Open);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, Files)).StatusCode);
    }

    private static int FreePort()
    {
        // Docker gives another free port at each start, and the connection string keeps the first one.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static HttpClient Client(ApiFactory factory) =>
        factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst", "Reviewer", "Admin"]));

    private static async Task AssertUnavailableAsync(HttpResponseMessage response)
    {
        var problem = JsonNode.Parse(await ProblemAssert.IsProblemAsync(response, HttpStatusCode.ServiceUnavailable))!;
        Assert.Equal("unavailable", (string?)problem["code"]);
        Assert.Equal(TimeSpan.FromSeconds(2), response.Headers.RetryAfter?.Delta);
    }

    private static async Task<(HttpResponseMessage Response, TimeSpan Took)> TimedAsync(Func<Task<HttpResponseMessage>> send)
    {
        var watch = Stopwatch.StartNew();
        return (await send(), watch.Elapsed);
    }

    private Task<HttpResponseMessage> GetAsync(HttpClient client, string path) =>
        client.GetAsync(new Uri(path, UriKind.Relative), _cancellationToken);
}
