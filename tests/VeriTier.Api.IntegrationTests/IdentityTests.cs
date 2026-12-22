using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;

namespace VeriTier.Api.IntegrationTests;

public sealed class IdentityTests(PostgresFixture postgres) : IAsyncDisposable
{
    private const string Me = "/api/v1/me";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly ApiFactory _production = new(postgres.ConnectionString);

    public static TheoryData<string> InvalidTokens => new()
    {
        "garbage",
        TestTokens.Create(issuer: "https://login.invalid/other/v2.0"),
        TestTokens.Create(audience: "another-api"),
        TestTokens.Create(age: TimeSpan.FromHours(2)),
        TestTokens.Create(key: new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32))),
    };

    public static TheoryData<string?, string?> TokensWithoutAccess => new()
    {
        { TestTokens.UserId, null },
        { TestTokens.UserId, "another_scope" },
        { null, "access_as_user" },
        { "not-a-guid", "access_as_user" },
        { Guid.Empty.ToString(), "access_as_user" },
    };

    public async ValueTask DisposeAsync() => await _production.DisposeAsync();

    [Fact]
    public async Task Me_Anonymous_Returns401() =>
        await ProblemAssert.IsProblemAsync(await GetMeAsync(_production.CreateClient()), HttpStatusCode.Unauthorized);

    [Theory]
    [MemberData(nameof(InvalidTokens), DisableDiscoveryEnumeration = true)]
    public async Task Me_InvalidToken_Returns401WithoutTokenDetails(string token)
    {
        var response = await GetMeAsync(_production.CreateClient().WithToken(token));

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Theory]
    [MemberData(nameof(TokensWithoutAccess))]
    public async Task Me_NoScopeOrUsableUserId_Returns403EvenWithRoles(string? userId, string? scope)
    {
        var token = TestTokens.Create(userId, scope, roles: ["Admin"]);

        await ProblemAssert.IsProblemAsync(
            await GetMeAsync(_production.CreateClient().WithToken(token)), HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(new string[0], new string[0], true)]
    [InlineData(new[] { "Analyst" }, new[] { "Analyst" }, false)]
    [InlineData(new[] { "Admin", "Analyst", "Unknown" }, new[] { "Analyst", "Admin" }, false)]
    public async Task Me_ValidToken_ReturnsAccessAndIsNotCached(string[] roles, string[] expected, bool isGuest)
    {
        var response = await GetMeAsync(_production.CreateClient().WithToken(TestTokens.Create(roles: roles)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        await AssertAccessAsync(response, TestTokens.UserId, expected, isGuest);
    }

    [Theory]
    [InlineData("analyst", "00000000-0000-4000-8000-000000000001", new[] { "Analyst" }, false)]
    [InlineData("analyst2", "00000000-0000-4000-8000-000000000002", new[] { "Analyst" }, false)]
    [InlineData("reviewer", "00000000-0000-4000-8000-000000000003", new[] { "Reviewer" }, false)]
    [InlineData("admin", "00000000-0000-4000-8000-000000000004", new[] { "Admin" }, false)]
    [InlineData("guest", "00000000-0000-4000-8000-000000000005", new string[0], true)]
    public async Task DevelopmentSignIn_KnownUser_GivesTheirAccess(string user, string userId, string[] roles, bool isGuest)
    {
        await using var development = new ApiFactory(postgres.ConnectionString, "Development");
        using var client = development.CreateClient();
        using var issued = await SignInAsync(client, user);
        var token = await issued.Content.ReadFromJsonAsync<JsonElement>(_cancellationToken);

        var response = await GetMeAsync(client.WithToken(token.GetProperty("accessToken").GetString()!));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertAccessAsync(response, userId, roles, isGuest);
    }

    [Theory]
    [InlineData("synthetic-stranger")]
    [InlineData("Analyst")]
    [InlineData(null)]
    public async Task DevelopmentSignIn_UnknownUser_Returns400WithoutTheValue(string? user)
    {
        await using var development = new ApiFactory(postgres.ConnectionString, "Development");
        using var client = development.CreateClient();
        using var response = await SignInAsync(client, user);

        var body = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.DoesNotContain("synthetic-stranger", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DevelopmentSignIn_Token_LastsOneHour()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var development = new ApiFactory(postgres.ConnectionString, "Development")
        {
            ConfigureServices = services => services.AddSingleton<TimeProvider>(clock),
        };
        using var client = development.CreateClient();
        using var response = await SignInAsync(client, "analyst");
        var token = await response.Content.ReadFromJsonAsync<JsonElement>(_cancellationToken);

        Assert.Equal(clock.GetUtcNow().AddHours(1), token.GetProperty("expiresAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task DevelopmentSignIn_Production_IsNotMapped()
    {
        using var client = _production.CreateClient().WithToken(TestTokens.Create());
        using var response = await SignInAsync(client, "analyst");

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DevelopmentSignIn_DevelopmentWithAuthority_IsNotMapped()
    {
        await using var factory = new ApiFactory(postgres.ConnectionString, "Development", settings: new()
        {
            ["Authentication:Schemes:Bearer:Authority"] = TestTokens.Authority,
            ["Authentication:Schemes:Bearer:Audience"] = TestTokens.Audience,
        })
        {
            ConfigureServices = ApiFactory.UseTestSigningKey,
        };
        using var client = factory.CreateClient().WithToken(TestTokens.Create());
        using var response = await SignInAsync(client, "analyst");

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.NotFound);
    }

    private Task<HttpResponseMessage> GetMeAsync(HttpClient client) =>
        client.GetAsync(new Uri(Me, UriKind.Relative), _cancellationToken);

    private Task<HttpResponseMessage> SignInAsync(HttpClient client, string? user) =>
        client.PostAsJsonAsync("/dev/token", new { user }, _cancellationToken);

    private async Task AssertAccessAsync(HttpResponseMessage response, string userId, string[] roles, bool isGuest)
    {
        var access = await response.Content.ReadFromJsonAsync<JsonElement>(_cancellationToken);
        Assert.Equal(userId, access.GetProperty("userId").GetString());
        Assert.Equal(roles, access.GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
        Assert.Equal(isGuest, access.GetProperty("isGuest").GetBoolean());
        Assert.Equal(3, access.EnumerateObject().Count());
    }
}
