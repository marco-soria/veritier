using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace VeriTier.Api.IntegrationTests;

public sealed class HostingTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly ApiFactory _production = new(postgres.ConnectionString);

    public async ValueTask DisposeAsync() => await _production.DisposeAsync();

    [Fact]
    public async Task Health_DatabaseStops_Returns503WhileAliveStays200()
    {
        await using var database = new PostgreSqlBuilder(PostgresFixture.Image).Build();
        await database.StartAsync(_cancellationToken);
        await using var factory = new ApiFactory(database.GetConnectionString());
        using var client = factory.CreateClient();
        await AssertStatusWordAsync(client, "/health", HttpStatusCode.OK, "Healthy");

        await database.StopAsync(_cancellationToken);

        await AssertStatusWordAsync(client, "/health", HttpStatusCode.ServiceUnavailable, "Unhealthy");
        await AssertStatusWordAsync(client, "/alive", HttpStatusCode.OK, "Healthy");
    }

    /// <summary>Everybody can call it without a limit, so it must not take the connections of the server.</summary>
    [Fact]
    public async Task Health_ManyAtOnceWhileTheDatabaseHangs_OpenOneConnection()
    {
        await using var line = new DatabaseLine(await postgres.CreateDatabaseAsync());
        await using var factory = new ApiFactory(line.ConnectionString);
        using var client = factory.CreateClient();
        line.Set(LineState.Silent);
        var before = line.Accepted;

        var answers = await Task.WhenAll(Enumerable.Range(0, 30).Select(
            _ => client.GetAsync(new Uri("/health", UriKind.Relative), _cancellationToken)));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.StatusCode));
        Assert.Equal(1, line.Accepted - before);
    }

    [Fact]
    public async Task Version_Anonymous_ReturnsOnlyTheSha()
    {
        using var response = await _production.CreateClient().GetAsync(new Uri("/api/v1/version", UriKind.Relative), _cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var property = Assert.Single((await response.Content.ReadFromJsonAsync<JsonElement>(_cancellationToken)).EnumerateObject());
        Assert.Equal("sha", property.Name);
        Assert.Matches("^([0-9a-f]{40}|dev)$", property.Value.GetString());
    }

    [Theory]
    [InlineData("dev", true)]
    [InlineData("0123456789abcdef0123456789abcdef01234567", true)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF01234567", false)]
    [InlineData("0123456", false)]
    [InlineData("main", false)]
    public async Task Build_VeriTierSha_AcceptsOnlyAFullShaOrDev(string sha, bool accepted)
    {
        using var build = Process.Start(new ProcessStartInfo("dotnet",
            ["msbuild", Repository.PathOf("src", "backend", "VeriTier.Api", "VeriTier.Api.csproj"), "-t:ValidateVeriTierSha", $"-p:VeriTierSha={sha}", "-nr:false", "-nologo"])
        {
            RedirectStandardOutput = true,
        })!;
        var output = await build.StandardOutput.ReadToEndAsync(_cancellationToken);
        await build.WaitForExitAsync(_cancellationToken);

        Assert.Equal(accepted, build.ExitCode == 0);
        Assert.Equal(!accepted, output.Contains("VeriTierSha must be", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnknownPath_SignedIn_Returns404Problem()
    {
        using var client = _production.CreateClient().WithToken(TestTokens.Create());

        await ProblemAssert.IsProblemAsync(
            await client.GetAsync(new Uri("/api/v1/nothing", UriKind.Relative), _cancellationToken), HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task UnhandledException_AnyEnvironment_Returns500WithFixedTitle(string environment)
    {
        await using var factory = new ApiFactory(postgres.ConnectionString, environment)
        {
            ConfigureServices = ApiFactory.UseTestSigningKey,
        };
        using var client = factory.CreateClient();
        client.WithToken(environment == "Production" ? TestTokens.Create() : await DevelopmentTokenAsync(client));
        using var content = new StringContent("synthetic-detail");

        var body = await ProblemAssert.IsProblemAsync(
            await client.PostAsync(new Uri(TestRoutes.Throw, UriKind.Relative), content, _cancellationToken),
            HttpStatusCode.InternalServerError);

        Assert.Equal("An unexpected error occurred.", JsonDocument.Parse(body).RootElement.GetProperty("title").GetString());
        Assert.DoesNotContain("synthetic-detail", body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
    }

    // TestServer has no body limit, so these two run on Kestrel.
    [Theory]
    [InlineData(64 * 1024, HttpStatusCode.OK)]
    [InlineData((64 * 1024) + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task Body_AtAndOverTheLimit_IsAcceptedThenRefused(int size, HttpStatusCode expected)
    {
        await using var factory = new ApiFactory(postgres.ConnectionString);
        factory.UseKestrel(0);
        using var client = factory.CreateClient().WithToken(TestTokens.Create());
        using var content = new ByteArrayContent(new byte[size]);

        using var response = await client.PostAsync(new Uri(TestRoutes.ReadBody, UriKind.Relative), content, _cancellationToken);

        Assert.False(response.Headers.Contains("Server"));
        Assert.Equal(expected, response.StatusCode);
        if (expected != HttpStatusCode.OK)
        {
            await ProblemAssert.IsProblemAsync(response, expected);
        }
    }

    [Theory]
    [InlineData("{ \"user\": ", HttpStatusCode.BadRequest)]
    [InlineData(null, HttpStatusCode.RequestEntityTooLarge)]
    public async Task DevelopmentSignIn_UnreadableBody_KeepsIts4xxStatus(string? body, HttpStatusCode expected)
    {
        await using var factory = new ApiFactory(postgres.ConnectionString, "Development");
        factory.UseKestrel(0);
        using var client = factory.CreateClient();
        using var content = new StringContent(
            body ?? $"{{ \"user\": \"{new string('a', 70_000)}\" }}", System.Text.Encoding.UTF8, "application/json");

        await ProblemAssert.IsProblemAsync(
            await client.PostAsync(new Uri("/dev/token", UriKind.Relative), content, _cancellationToken), expected);
    }

    [Theory]
    [InlineData("ConnectionStrings:veritier", "")]
    [InlineData("Authentication:Schemes:Bearer:Authority", "")]
    [InlineData("Authentication:Schemes:Bearer:Authority", "https://login.invalid/a\r\n")]
    [InlineData("Authentication:Schemes:Bearer:Authority", "http://login.invalid/a")]
    [InlineData("Authentication:Schemes:Bearer:Audience", "")]
    [InlineData("Authentication:Schemes:Bearer:Audience", "synthetic audience")]
    [InlineData("ForwardedHeaders:KnownNetworks", "synthetic-network")]
    [InlineData("RateLimiting:SignedInPerMinute", "0")]
    [InlineData("DocumentHash:Key", "")]
    // The placeholder of deploy/compose/.env.example.
    [InlineData("DocumentHash:Key", "change-me")]
    // 31 bytes.
    [InlineData("DocumentHash:Key", "c3ludGhldGljLWtleS1vZi0zMS1ieXRlcy1vbmx5LQ==")]
    public async Task Start_ProductionWithBadSetting_FailsNamingTheKeyNotTheValue(string key, string value)
    {
        await using var factory = new ApiFactory(postgres.ConnectionString, settings: new() { [key] = value });

        var exception = Assert.ThrowsAny<Exception>(() => factory.Server).ToString();

        Assert.Contains(key.Split(':')[^1], exception, StringComparison.OrdinalIgnoreCase);
        if (value.Length > 1)
        {
            Assert.DoesNotContain(value, exception, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("Production", new[] { "/alive", "/api/v1/version", "/health" })]
    [InlineData("Development", new[]
        { "/alive", "/api/v1/version", "/dev/token", "/health", "/openapi/{documentName}.json", "/scalar" })]
    public async Task Endpoints_All_HaveAPolicyOrAreOnTheAnonymousAllowList(string environment, string[] anonymous)
    {
        await using var factory = new ApiFactory(postgres.ConnectionString, environment);
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.Cast<RouteEndpoint>().ToArray();

        Assert.Contains(endpoints, endpoint => endpoint.RoutePattern.RawText == "/api/v1/me");
        Assert.Equal(anonymous, endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            // Scalar has a few files under its address, and their names are its own.
            .Select(endpoint => endpoint.RoutePattern.RawText!.StartsWith("/scalar", StringComparison.Ordinal)
                ? "/scalar" : endpoint.RoutePattern.RawText)
            .Distinct()
            .Order(StringComparer.Ordinal));
        Assert.All(
            endpoints.Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null),
            endpoint => Assert.Contains(
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), data => !string.IsNullOrEmpty(data.Policy)));
    }

    private async Task<string> DevelopmentTokenAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/dev/token", new { user = "analyst" }, _cancellationToken);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(_cancellationToken)).GetProperty("accessToken").GetString()!;
    }

    private async Task AssertStatusWordAsync(HttpClient client, string path, HttpStatusCode status, string word)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), _cancellationToken);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(word, await response.Content.ReadAsStringAsync(_cancellationToken));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }
}
