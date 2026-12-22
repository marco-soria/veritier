using System.Globalization;
using System.Net;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Anonymous callers are limited per address, so a limit of one shows which address the Api believed.</summary>
public sealed class RequestTrustTests(PostgresFixture postgres)
{
    private const string Network = "10.91.0.0/24";
    private const string TrustedPeer = "10.91.0.5";
    private const string UntrustedPeer = "192.0.2.9";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(TrustedPeer, Network, "203.0.113.1", "203.0.113.2", false)] // Two clients behind the proxy.
    [InlineData("::ffff:10.91.0.5", Network, "203.0.113.1", "203.0.113.2", false)] // The same on a dual-stack socket.
    [InlineData(TrustedPeer, Network, "198.51.100.1, 203.0.113.1", "198.51.100.2, 203.0.113.1", true)] // Spoofed left entry.
    [InlineData(UntrustedPeer, Network, "203.0.113.1", "203.0.113.2", true)] // Untrusted peer: header ignored.
    [InlineData(TrustedPeer, "", "203.0.113.1", "203.0.113.2", true)] // No list: loopback only.
    [InlineData("127.0.0.1", "", "203.0.113.1", "203.0.113.2", false)]
    [InlineData("127.0.0.1", Network, "203.0.113.1", "203.0.113.2", true)] // A list replaces the loopback default.
    public async Task ForwardedFor_TwoCallers_ShareAPartitionOnlyWhenTheyAreOneClient(
        string peer, string networks, string first, string second, bool shared)
    {
        await using var factory = new ApiFactory(postgres.ConnectionString, peer: IPAddress.Parse(peer), settings: new()
        {
            ["RateLimiting:AnonymousPerMinute"] = "1",
            ["ForwardedHeaders:KnownNetworks"] = networks,
        });
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await GetVersionAsync(client, first)).StatusCode);
        Assert.Equal(
            shared ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK, (await GetVersionAsync(client, second)).StatusCode);
    }

    // ASPNETCORE_FORWARDEDHEADERS_ENABLED clears the trusted lists, which would trust every peer.
    [Theory]
    [InlineData(UntrustedPeer, "", true)]
    [InlineData(TrustedPeer, "", true)]
    [InlineData("127.0.0.1", "", false)]
    [InlineData("::1", "", false)]
    [InlineData(UntrustedPeer, Network, true)]
    [InlineData(TrustedPeer, Network, false)]
    public async Task ForwardedFor_PlatformSwitchOn_StillTrustsOnlyTheConfiguredPeers(
        string peer, string networks, bool ignored)
    {
        await using var factory = new ApiFactory(postgres.ConnectionString, peer: IPAddress.Parse(peer), settings: new()
        {
            ["ForwardedHeaders_Enabled"] = "true",
            ["RateLimiting:AnonymousPerMinute"] = "1",
            ["ForwardedHeaders:KnownNetworks"] = networks,
        });
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await GetVersionAsync(client, "203.0.113.1")).StatusCode);
        Assert.Equal(
            ignored ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK,
            (await GetVersionAsync(client, "203.0.113.2")).StatusCode);
    }

    [Fact]
    public async Task RateLimit_Exceeded_Returns429WithRetryAfterAndSparesHealth()
    {
        await using var factory = new ApiFactory(
            postgres.ConnectionString, settings: new() { ["RateLimiting:AnonymousPerMinute"] = "1" });
        using var client = factory.CreateClient();
        await GetVersionAsync(client);

        var rejected = await GetVersionAsync(client);

        await ProblemAssert.IsProblemAsync(rejected, HttpStatusCode.TooManyRequests);
        Assert.InRange(int.Parse(rejected.Headers.GetValues("Retry-After").Single(), CultureInfo.InvariantCulture), 1, 60);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/health", UriKind.Relative), _cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/alive", UriKind.Relative), _cancellationToken)).StatusCode);
    }

    [Fact]
    public async Task RateLimit_SignedIn_CountsPerUser()
    {
        await using var factory = new ApiFactory(
            postgres.ConnectionString, settings: new() { ["RateLimiting:SignedInPerMinute"] = "1" });
        using var one = factory.CreateClient().WithToken(TestTokens.Create());
        using var other = factory.CreateClient().WithToken(TestTokens.Create("00000000-0000-4000-8000-0000000000bb"));

        Assert.Equal(HttpStatusCode.OK, (await GetVersionAsync(one)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await GetVersionAsync(one)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetVersionAsync(other)).StatusCode);
    }

    private Task<HttpResponseMessage> GetVersionAsync(HttpClient client, string? forwardedFor = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/version");
        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        return client.SendAsync(request, _cancellationToken);
    }
}
