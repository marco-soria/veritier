using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VeriTier.Adapters.Persistence;
using VeriTier.Adapters.ScreeningLists;
using VeriTier.Domain.Screening;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Screening lists through the Api, and what PostgreSQL holds afterwards. Every test has its own database.</summary>
public sealed class ScreeningListTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Lists = "/api/v1/screening-lists";
    private const string Edition = "2026-12";
    private const string NextEdition = "2026-12-24";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private string _database = null!;
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CreateDatabaseAsync();
        _factory = new ApiFactory(_database);
        _admin = Client("Admin");
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Publish_ThenRead_AnswersEqualTheNextGet()
    {
        var available = await GetAsync(_admin, $"{Lists}/available");
        Assert.Equal((Edition, "2026-12-01", 240, false), ((string?)available["edition"], (string?)available["date"],
            (int)available["entryCount"]!, (bool)available["isPublished"]!));
        Assert.Equal("[]", (await GetAsync(_admin, Lists)).ToJsonString());

        using var published = await PublishAsync();

        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        Assert.True(published.Headers.CacheControl?.NoStore);
        var answer = (await published.Content.ReadFromJsonAsync<JsonNode>(_cancellationToken))!;
        Assert.Equal((1, Edition, 240), ((int)answer["number"]!, (string?)answer["edition"], (int)answer["entryCount"]!));
        Assert.Equal($"[{answer.ToJsonString()}]", (await GetAsync(_admin, Lists)).ToJsonString());
        var page = await GetAsync(_admin, published.Headers.Location!.ToString());
        Assert.Equal(answer.ToJsonString(), page["list"]!.ToJsonString());
        // The next one is offered at once, and the last one stays.
        var next = await GetAsync(_admin, $"{Lists}/available");
        Assert.Equal((NextEdition, "2026-12-24", 246, false), ((string?)next["edition"], (string?)next["date"],
            (int)next["entryCount"]!, (bool)next["isPublished"]!));
        Assert.Equal("ScreeningListPublished:ScreeningListVersion:Published:" + answer["id"], await Database.ScalarAsync<string>(
            _database, "SELECT string_agg(concat_ws(':', action, entity_type, state_before, state_after, entity_id), ',') FROM audit_entries"));
        await AssertChainAsync(1);
    }

    [Fact]
    public async Task Publish_StoredVersion_LoadsAsItWasReleased()
    {
        await AssertStatusAsync(201, PublishAsync());
        var source = (await new EmbeddedScreeningListSource().GetEditionsAsync(_cancellationToken))[0];

        await using var scope = _factory.Services.CreateAsyncScope();
        var list = await scope.ServiceProvider.GetRequiredService<VeriTierDbContext>().ScreeningLists.AsNoTracking()
            .SingleAsync(_cancellationToken);

        Assert.Equal(ScreeningListVersion.CurrentThreshold, list.Threshold);
        Assert.Equal(
            source.Entries.Select(entry => Describe(entry.Reference, entry.Kind, entry.Name, entry.OtherNames, entry.DateOfBirth, entry.Nationalities)),
            list.Entries.OrderBy(entry => entry.Reference, StringComparer.Ordinal).Select(entry => Describe(
                entry.Reference, entry.Kind.ToString(), entry.Name.Value, entry.OtherNames.Select(name => name.Value),
                entry.DateOfBirth?.ToString("yyyy-MM-dd", null), entry.Nationalities.Select(country => country.Code))));

        static string Describe(
            string reference, string kind, string name, IEnumerable<string> others, string? date, IEnumerable<string> countries) =>
            $"{reference}|{kind}|{name}|{string.Join(';', others)}|{date}|{string.Join(';', countries)}";
    }

    [Fact]
    public async Task Publish_EveryEdition_IsInTheirOrderAndTheLastOneStaysAvailable()
    {
        await ProblemAsync(await PublishAsync(NextEdition), HttpStatusCode.Conflict, "edition_changed");
        await AssertStatusAsync(201, PublishAsync());
        await AssertStatusAsync(201, PublishAsync(NextEdition));

        var available = await GetAsync(_admin, $"{Lists}/available");
        Assert.Equal((NextEdition, true), ((string?)available["edition"], (bool)available["isPublished"]!));
        await ProblemAsync(await PublishAsync(), HttpStatusCode.Conflict, "edition_already_published");
        await ProblemAsync(await PublishAsync(NextEdition), HttpStatusCode.Conflict, "edition_already_published");
        Assert.Equal([2, 1], (await GetAsync(_admin, Lists)).AsArray().Select(list => (int)list!["number"]!));
        await AssertRowsAsync(lists: 2, entries: 486, audit: 2);
    }

    [Theory]
    [InlineData(null, 401, 401)]
    [InlineData("", 200, 403)]
    [InlineData("Analyst", 200, 403)]
    [InlineData("Reviewer", 200, 403)]
    [InlineData("Admin", 200, 201)]
    public async Task Endpoints_EachRole_ReadOrPublishAsAllowed(string? roles, int read, int publish)
    {
        using var client = roles is null
            ? _factory.CreateClient()
            : Client(roles.Split(',', StringSplitOptions.RemoveEmptyEntries));

        await AssertStatusAsync(publish == 201 ? 200 : publish, client.GetAsync(Relative($"{Lists}/available"), _cancellationToken));
        await AssertStatusAsync(publish, PublishAsync(client: client));
        if (publish != 201)
        {
            await AssertStatusAsync(201, PublishAsync());
        }

        var id = await Database.ScalarAsync<Guid>(_database, "SELECT id FROM screening_lists");
        await AssertStatusAsync(read, client.GetAsync(Relative(Lists), _cancellationToken));
        await AssertStatusAsync(read, client.GetAsync(Relative($"{Lists}/{id}/entries"), _cancellationToken));
    }

    [Fact]
    public async Task Publish_AdminWithoutTheScope_IsForbidden()
    {
        using var client = _factory.CreateClient().WithToken(TestTokens.Create(scope: null, roles: ["Admin"]));

        await AssertStatusAsync(403, PublishAsync(client: client));
    }

    [Fact]
    public async Task Publish_AgainChangedOrMissing_IsRefusedAndWritesNothing()
    {
        await AssertStatusAsync(201, PublishAsync());
        var id = await Database.ScalarAsync<Guid>(_database, "SELECT id FROM screening_lists");

        var again = await ProblemAsync(await PublishAsync(), HttpStatusCode.Conflict, "edition_already_published");
        Assert.Equal(id, (Guid)again["existingId"]!);
        await ProblemAsync(await PublishAsync("2026-11"), HttpStatusCode.Conflict, "edition_changed");
        var missing = await ProblemAsync(await PublishAsync(null), HttpStatusCode.BadRequest, "invalid_fields");
        Assert.Equal("""[{"field":"edition","code":"required"}]""", missing["errors"]!.ToJsonString());

        await AssertRowsAsync(lists: 1, entries: 240, audit: 1);
    }

    [Fact]
    public async Task Publish_TwoAdminsAtOnce_OneIsSavedAndTheOtherGetsItsId()
    {
        var responses = await Database.RaceAsync(
            _database, UnitOfWork.AdvisoryLockKey, () => PublishAsync(), () => PublishAsync());

        var saved = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        var refused = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        var problem = await ProblemAsync(refused, HttpStatusCode.Conflict, "edition_already_published");
        var answer = (await saved.Content.ReadFromJsonAsync<JsonNode>(_cancellationToken))!;
        Assert.Equal((Guid)answer["id"]!, (Guid)problem["existingId"]!);
        await AssertRowsAsync(lists: 1, entries: 240, audit: 1);
        await AssertChainAsync(1);
    }

    [Theory]
    [InlineData("ALTER TABLE screening_entries ADD CONSTRAINT synthetic_failure CHECK (reference <> 'SAN-0160')")]
    [InlineData("ALTER TABLE audit_entries ADD CONSTRAINT synthetic_failure CHECK (sequence < 1)")]
    public async Task Publish_OnePartCannotBeSaved_SavesNothing(string sql)
    {
        await GetAsync(_admin, Lists);
        await Database.ExecuteAsync(_database, sql);

        await ProblemAssert.IsProblemAsync(await PublishAsync(), HttpStatusCode.InternalServerError);

        await AssertRowsAsync(lists: 0, entries: 0, audit: 0);
    }

    [Fact]
    public async Task ListEntries_SeveralPages_ShowsEveryEntryOnceByReference()
    {
        await AssertStatusAsync(201, PublishAsync());
        var id = await Database.ScalarAsync<Guid>(_database, "SELECT id FROM screening_lists");

        var sizes = new List<int>();
        var seen = new List<string>();
        string? next = null;
        do
        {
            var page = await GetAsync(_admin, $"{Lists}/{id}/entries{(next is null ? string.Empty : $"?after={next}")}");
            var references = page["items"]!.AsArray().Select(item => (string)item!["reference"]!).ToArray();
            sizes.Add(references.Length);
            seen.AddRange(references);
            next = (string?)page["next"];
        }
        while (next is not null);

        Assert.Equal([50, 50, 50, 50, 40], sizes);
        Assert.Equal(240, seen.Distinct().Count());
        Assert.Equal(seen.Order(StringComparer.Ordinal), seen);
    }

    [Fact]
    public async Task ListEntries_UnknownListOrBadCursor_IsRefused()
    {
        await ProblemAsync(
            await _admin.GetAsync(Relative($"{Lists}/{Guid.CreateVersion7()}/entries"), _cancellationToken),
            HttpStatusCode.NotFound, "screening_list_not_found");
        await AssertStatusAsync(404, _admin.GetAsync(Relative($"{Lists}/synthetic/entries"), _cancellationToken));
        foreach (var after in new[] { "%00", "san-0001", "Zorvan%20Quillmar", string.Empty })
        {
            var problem = await ProblemAsync(
                await _admin.GetAsync(Relative($"{Lists}/{Guid.CreateVersion7()}/entries?after={after}"), _cancellationToken),
                HttpStatusCode.BadRequest, "invalid_fields");
            Assert.Equal("""[{"field":"after","code":"invalid"}]""", problem["errors"]!.ToJsonString());
        }
    }

    private static Uri Relative(string path) => new(path, UriKind.Relative);

    private static async Task AssertStatusAsync(int expected, Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        Assert.Equal(expected, (int)response.StatusCode);
    }

    private static async Task<JsonObject> ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var problem = JsonNode.Parse(await ProblemAssert.IsProblemAsync(response, status))!.AsObject();
        Assert.Equal(code, (string?)problem["code"]);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return problem;
    }

    private HttpClient Client(params string[] roles) => _factory.CreateClient().WithToken(TestTokens.Create(roles: roles));

    private Task<HttpResponseMessage> PublishAsync(string? edition = Edition, HttpClient? client = null) =>
        (client ?? _admin).PostAsJsonAsync(Lists, new { edition }, _cancellationToken);

    private async Task<JsonNode> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(Relative(path), _cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return (await response.Content.ReadFromJsonAsync<JsonNode>(_cancellationToken))!;
    }

    private async Task AssertRowsAsync(long lists, long entries, long audit)
    {
        Assert.Equal(lists, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM screening_lists"));
        Assert.Equal(entries, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM screening_entries"));
        Assert.Equal(audit, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM audit_entries"));
    }

    private async Task AssertChainAsync(int length)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var entries = await scope.ServiceProvider.GetRequiredService<VeriTierDbContext>().AuditEntries.AsNoTracking()
            .OrderBy(entry => entry.Sequence).ToListAsync(_cancellationToken);
        Assert.Equal(length, entries.Count);
        Assert.All(entries, entry => Assert.Equal(entry.ComputeHash(), entry.Hash));
    }
}
