using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using VeriTier.Adapters.Persistence;
using VeriTier.Domain.Audit;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Customer files through the Api, and what PostgreSQL holds afterwards. Every test has its own database.</summary>
public sealed class CustomerFileTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Files = "/api/v1/customer-files";
    private const string Analyst = "00000000-0000-4000-8000-0000000000a1";
    private const string Reviewer = "00000000-0000-4000-8000-0000000000a2";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private string _database = null!;
    private ApiFactory _factory = null!;
    private HttpClient _analyst = null!;
    private HttpClient _reviewer = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CreateDatabaseAsync();
        _factory = new ApiFactory(_database);
        _analyst = Client(Analyst, "Analyst");
        _reviewer = Client(Reviewer, "Reviewer");
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Create_ThenEdit_AnswersEqualTheNextGet()
    {
        using var created = await _analyst.PostAsJsonAsync(Files, SyntheticFile.Body(), _cancellationToken);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True(created.Headers.CacheControl?.NoStore);
        var answer = await JsonAsync(created);
        var location = created.Headers.Location!.ToString();
        Assert.Equal($"{Files}/{answer["id"]}", location);
        Assert.Equal(("Draft", 1), ((string?)answer["status"], (int)answer["version"]!));
        Assert.Equal("1990-02-03", (string?)answer["dateOfBirth"]);
        Assert.Equal("3456", (string?)answer["documentLast4"]);
        Assert.DoesNotContain("fingerprint", answer.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        // Times included: both sides are cut to the microseconds PostgreSQL keeps.
        AssertJson(answer, await GetAsync(location));

        using var edited = await _reviewer.PutAsJsonAsync(
            location, SyntheticFile.Body(version: 1, number: null, givenName: "Yxwina"), _cancellationToken);

        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.True(edited.Headers.CacheControl?.NoStore);
        answer = await JsonAsync(edited);
        Assert.Equal(("Yxwina", 2, "3456"), ((string?)answer["givenName"], (int)answer["version"]!, (string?)answer["documentLast4"]));
        AssertJson(answer, await GetAsync(location));
        Assert.Equal($"{Analyst},{Reviewer}", await Database.ScalarAsync<string>(
            _database, "SELECT string_agg(user_id::text, ',' ORDER BY user_id) FROM customer_file_preparers"));
        Assert.Equal("CustomerFileCreated::Draft,CustomerFileEdited:Draft:Draft", await Database.ScalarAsync<string>(_database,
            "SELECT string_agg(concat_ws(':', action, coalesce(state_before, ''), state_after), ',' ORDER BY sequence) FROM audit_entries"));
        await AssertChainAsync(2);
    }

    [Theory]
    [InlineData(null, 401, 401)]
    [InlineData("", 200, 403)]
    [InlineData("Analyst", 200, 201)]
    [InlineData("Reviewer", 200, 201)]
    [InlineData("Admin", 200, 403)]
    [InlineData("Admin,Analyst", 200, 201)]
    public async Task Endpoints_EachRole_ReadOrWriteAsAllowed(string? roles, int read, int write)
    {
        var existing = await CreateAsync("ZZ000001");
        using var client = roles is null
            ? _factory.CreateClient()
            : Client(Analyst, roles.Split(',', StringSplitOptions.RemoveEmptyEntries));

        await AssertStatusAsync(read, client.GetAsync(Relative(Files), _cancellationToken));
        await AssertStatusAsync(read, client.GetAsync(Relative($"{Files}/{existing}"), _cancellationToken));
        await AssertStatusAsync(write, client.PostAsJsonAsync(Files, SyntheticFile.Body(), _cancellationToken));
        await AssertStatusAsync(write == 201 ? 200 : write, client.PutAsJsonAsync(
            $"{Files}/{existing}", SyntheticFile.Body(version: 1, number: null), _cancellationToken));
    }

    [Fact]
    public async Task Create_AnalystWithoutTheScope_IsForbidden()
    {
        using var client = _factory.CreateClient().WithToken(TestTokens.Create(scope: null, roles: ["Analyst"]));

        await AssertStatusAsync(403, client.PostAsJsonAsync(Files, SyntheticFile.Body(), _cancellationToken));
    }

    [Fact]
    public async Task Create_InvalidFields_ListsFieldAndCodeAndSavesNothing()
    {
        var body = SyntheticFile.Body(number: "ZZ/SECRET");
        body["givenName"] = "Zyx9";
        body["occupation"] = "0";
        body["dateOfBirth"] = "03/02/1990";
        body.Remove("isPoliticallyExposed");

        using var response = await _analyst.PostAsJsonAsync(Files, body, _cancellationToken);

        var problem = await ProblemAsync(response, HttpStatusCode.BadRequest, "invalid_fields");
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(
            ["dateOfBirth:invalid", "documentNumber:invalid", "givenName:invalid", "isPoliticallyExposed:required", "occupation:invalid"],
            problem["errors"]!.AsArray().Select(error => $"{error!["field"]}:{error["code"]}").Order(StringComparer.Ordinal));
        await AssertRowsAsync(files: 0, entries: 0);
    }

    [Theory]
    [InlineData("{ \"givenName\": ")]
    [InlineData("null")]
    [InlineData("")]
    [InlineData("{ \"givenName\": 7 }")]
    [InlineData("{ \"isPoliticallyExposed\": \"no\" }")]
    public async Task Create_UnreadableBody_IsAMalformedRequest(string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await _analyst.PostAsync(Relative(Files), content, _cancellationToken);

        var problem = await ProblemAsync(response, HttpStatusCode.BadRequest, "malformed_request");
        Assert.False(problem.ContainsKey("errors"));
    }

    [Theory]
    [InlineData("givenName", "\\ud800")]
    [InlineData("familyName", "Testperson\\udc00")]
    [InlineData("documentNumber", "ZZ123456\\ud800")]
    [InlineData("occupation", "\\ud800")]
    public async Task Create_LoneSurrogateAsAnEscape_Is400WithoutTheValue(string field, string escaped)
    {
        var body = SyntheticFile.Body();
        body[field] = "@";
        using var content = new StringContent(
            body.ToJsonString().Replace("@", escaped, StringComparison.Ordinal), Encoding.UTF8, "application/json");

        using var response = await _analyst.PostAsync(Relative(Files), content, _cancellationToken);

        var problem = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Contains("\"code\"", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("Testperson", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("ud800", problem, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("udc00", problem, StringComparison.OrdinalIgnoreCase);
        await AssertRowsAsync(files: 0, entries: 0);
    }

    [Fact]
    public async Task Create_OversizedBody_StaysA413WithoutTheCode()
    {
        await using var factory = new ApiFactory(_database);
        // TestServer has no body limit.
        factory.UseKestrel(0);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst"]));

        using var response = await client.PostAsJsonAsync(
            Files, SyntheticFile.Body(givenName: new string('a', 70_000)), _cancellationToken);

        var body = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.RequestEntityTooLarge);
        Assert.DoesNotContain("malformed_request", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_UnknownStaleOrDuplicate_IsRefusedAndWritesNothing()
    {
        var first = await CreateAsync("ZZ000001");
        var second = await CreateAsync("ZZ000002");

        await ProblemAsync(
            await PutAsync(_analyst, Guid.CreateVersion7(), version: 1), HttpStatusCode.NotFound, "customer_file_not_found");
        await ProblemAsync(await PutAsync(_analyst, first, version: 2), HttpStatusCode.Conflict, "stale_version");
        var duplicate = await ProblemAsync(
            await PutAsync(_analyst, second, version: 1, number: "zz-000.001"), HttpStatusCode.Conflict, "duplicate_document");

        Assert.Equal(first, (Guid)duplicate["existingId"]!);
        await AssertRowsAsync(files: 2, entries: 2);
    }

    // Nothing creates this status yet. A release learns it before one writes it (VT-D-084).
    [Fact]
    public async Task SubmittedFile_ReadAndEdited_IsShownAndRefused()
    {
        var id = await CreateAsync("ZZ000001");
        var other = await CreateAsync("ZZ000002");
        await Database.ExecuteAsync(_database, $"UPDATE customer_files SET status = 'Submitted' WHERE id = '{id}'");

        var before = await GetAsync($"{Files}/{id}");
        Assert.Equal("Submitted", (string?)before["status"]);
        var items = (await GetAsync(Files))["items"]!.AsArray();
        Assert.Equal([$"{other}:Draft", $"{id}:Submitted"], items.Select(item => $"{item!["id"]}:{item["status"]}"));

        await ProblemAsync(await PutAsync(_analyst, id, version: 1), HttpStatusCode.Conflict, "not_a_draft");
        await ProblemAsync(await PutAsync(_analyst, id, version: 2), HttpStatusCode.Conflict, "stale_version");
        var duplicate = await ProblemAsync(
            await _analyst.PostAsJsonAsync(Files, SyntheticFile.Body("ZZ000001"), _cancellationToken),
            HttpStatusCode.Conflict,
            "duplicate_document");
        Assert.Equal(id, (Guid)duplicate["existingId"]!);

        AssertJson(before, await GetAsync($"{Files}/{id}"));
        await AssertStatusAsync(200, PutAsync(_analyst, other, version: 1));
        await AssertRowsAsync(files: 2, entries: 3);
        await AssertChainAsync(3);
    }

    [Fact]
    public async Task Get_Unknown_IsNotFound() => await ProblemAsync(
        await _analyst.GetAsync(Relative($"{Files}/{Guid.CreateVersion7()}"), _cancellationToken),
        HttpStatusCode.NotFound,
        "customer_file_not_found");

    [Fact]
    public async Task List_SeveralPages_ShowsEveryFileOnceNewestFirst()
    {
        await using var roomy = new ApiFactory(_database, settings: new() { ["RateLimiting:SignedInPerMinute"] = "10000" });
        using var client = roomy.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst"]));
        for (var index = 0; index < 101; index++)
        {
            await AssertStatusAsync(201, client.PostAsJsonAsync(Files, SyntheticFile.Body($"ZZ{index:000000}"), _cancellationToken));
        }

        var sizes = new List<int>();
        var seen = new List<Guid>();
        Guid? next = null;
        do
        {
            using var response = await client.GetAsync(Relative(next is null ? Files : $"{Files}?after={next}"), _cancellationToken);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var page = await JsonAsync(response);
            var ids = page["items"]!.AsArray().Select(item => (Guid)item!["id"]!).ToArray();
            sizes.Add(ids.Length);
            seen.AddRange(ids);
            next = (Guid?)page["next"];
            if (sizes.Count == 1)
            {
                // A file added while someone pages is not repeated and moves nothing.
                await AssertStatusAsync(201, client.PostAsJsonAsync(Files, SyntheticFile.Body("ZZ999999"), _cancellationToken));
            }
        }
        while (next is not null);

        Assert.Equal([50, 50, 1], sizes);
        Assert.Equal(101, seen.Distinct().Count());
        Assert.Equal(string.Join(',', seen), await Database.ScalarAsync<string>(_database,
            "SELECT string_agg(id::text, ',' ORDER BY id DESC) FROM customer_files WHERE id <= '" + seen[0] + "'"));
    }

    [Fact]
    public async Task List_EachFilterAloneAndTogether_PagesThroughItsFilesOnly()
    {
        // The rows are the subject here, not how they came to be.
        await CreateAsync("ZZ000001");
        await Database.ExecuteAsync(_database, """
            CREATE TEMP TABLE copies AS SELECT customer_files.* FROM customer_files, generate_series(1, 180);
            UPDATE copies SET id = uuidv7(), document_fingerprint = sha256(gen_random_uuid()::text::bytea);
            WITH numbered AS (SELECT id, row_number() OVER (ORDER BY id) % 3 AS remainder FROM copies)
            UPDATE copies SET status = 'Submitted', points = 5, tier = CASE remainder WHEN 0 THEN 'Enhanced' ELSE 'Standard' END
            FROM numbered WHERE numbered.id = copies.id AND remainder < 2;
            INSERT INTO customer_files SELECT * FROM copies;
            """);

        foreach (var (query, condition, pages) in new[]
        {
            ("status=Draft", "status = 'Draft'", new[] { 50, 11 }),
            ("status=Submitted", "status = 'Submitted'", [50, 50, 20]),
            ("tier=Enhanced", "tier = 'Enhanced'", [50, 10]),
            ("status=Submitted&tier=Standard", "tier = 'Standard'", [50, 10]),
            ("status=Draft&tier=Enhanced", "false", [0]),
        })
        {
            var sizes = new List<int>();
            var seen = new List<Guid>();
            Guid? next = null;
            do
            {
                var page = await GetAsync($"{Files}?{query}" + (next is null ? string.Empty : $"&after={next}"));
                seen.AddRange(page["items"]!.AsArray().Select(item => (Guid)item!["id"]!));
                sizes.Add(page["items"]!.AsArray().Count);
                next = (Guid?)page["next"];
            }
            while (next is not null);

            Assert.Equal(pages, sizes);
            Assert.Equal(string.Join(',', seen), await Database.ScalarAsync<string>(_database,
                $"SELECT coalesce(string_agg(id::text, ',' ORDER BY id DESC), '') FROM customer_files WHERE {condition}"));
        }
    }

    [Theory]
    [InlineData("status=draft", "status:invalid")]
    [InlineData("status=0", "status:invalid")]
    [InlineData("tier=Enhanced&tier=Standard", "tier:invalid")]
    [InlineData("tier=", "tier:required")]
    [InlineData("status=Synthetic&tier=Synthetic", "status:invalid,tier:invalid")]
    public async Task List_UnknownFilter_Is400WithItsFieldCodeAndWithoutTheValue(string query, string expected)
    {
        using var response = await _analyst.GetAsync(Relative($"{Files}?{query}"), _cancellationToken);

        var problem = await ProblemAsync(response, HttpStatusCode.BadRequest, "invalid_fields");
        Assert.Equal(expected, string.Join(',', problem["errors"]!.AsArray().Select(error => $"{error!["field"]}:{error["code"]}")));
        Assert.DoesNotContain("Synthetic", problem.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_AfterThatIsNotAnId_IsAMalformedRequest() => await ProblemAsync(
        await _analyst.GetAsync(Relative($"{Files}?after=synthetic"), _cancellationToken),
        HttpStatusCode.BadRequest,
        "malformed_request");

    /// <summary>As the end-to-end tests do. PostgreSQL is shared with other apps, so the api must not take its connections: 20, with that of /health.</summary>
    [Fact]
    public async Task Create_ManyAtOnceWithAHealthCheck_AllSucceedWithinTwentyConnections()
    {
        const int pool = 19;
        const int count = 105;
        // Counts the connections of this api alone, also those that end at once.
        await using var line = new DatabaseLine(_database);
        await using var factory = new ApiFactory(line.ConnectionString);
        using var analyst = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst"]));
        await using var holder = await Database.OpenAsync(_database);
        await using (var take = new NpgsqlCommand($"SELECT pg_advisory_lock({UnitOfWork.AdvisoryLockKey})", holder))
        {
            await take.ExecuteNonQueryAsync(_cancellationToken);
        }

        // No commit can end before the lock is free, so every request that gets a connection keeps it.
        var running = Enumerable.Range(0, count).Select(index => Task.Run(
            () => analyst.PostAsJsonAsync(Files, SyntheticFile.Body($"ZZ{index:000000}"), _cancellationToken), _cancellationToken)).ToArray();
        const string waiting = "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'";
        while (await Database.ScalarAsync<long>(_database, waiting) < pool)
        {
            Assert.DoesNotContain(running, task => task.IsCompleted);
            await Task.Delay(50, _cancellationToken);
        }

        // Time for a pool without the limit to grow.
        await Task.Delay(500, _cancellationToken);
        Assert.Equal(pool, line.MostOpen);
        // It does not wait for the pool.
        using var health = await analyst.GetAsync(Relative("/health"), _cancellationToken);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(pool + 1, line.MostOpen);
        await holder.DisposeAsync();

        foreach (var response in await Task.WhenAll(running))
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            }
        }

        Assert.Equal(pool + 1, line.MostOpen);
        await AssertChainAsync(count);
    }

    [Fact]
    public async Task Create_SameDocumentTwiceAtOnce_OneIsSavedAndTheOtherGetsItsId()
    {
        await CreateAsync("ZZ000001");

        var responses = await Database.RaceAsync(_database, UnitOfWork.AdvisoryLockKey,
            () => _analyst.PostAsJsonAsync(Files, SyntheticFile.Body(), _cancellationToken),
            () => _reviewer.PostAsJsonAsync(Files, SyntheticFile.Body("zz 123-456"), _cancellationToken));

        var saved = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        var refused = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        var problem = await ProblemAsync(refused, HttpStatusCode.Conflict, "duplicate_document");
        Assert.Equal((Guid)(await JsonAsync(saved))["id"]!, (Guid)problem["existingId"]!);
        await AssertRowsAsync(files: 2, entries: 2);
        await AssertChainAsync(2);
    }

    // The same new preparer twice makes PostgreSQL report the preparer's key instead of the old version.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Edit_OneVersionTwiceAtOnce_OneIsSavedAndTheOtherIsStale(bool sameNewPreparer)
    {
        var id = await CreateAsync("ZZ000001");

        var responses = await Database.RaceAsync(_database, UnitOfWork.AdvisoryLockKey,
            () => PutAsync(_reviewer, id, version: 1),
            () => PutAsync(sameNewPreparer ? _reviewer : _analyst, id, version: 1));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var refused = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        await ProblemAsync(refused, HttpStatusCode.Conflict, "stale_version");
        await AssertRowsAsync(files: 1, entries: 2);
        Assert.Equal(2, await Database.ScalarAsync<int>(_database, "SELECT version FROM customer_files"));
    }

    [Fact]
    public async Task Create_TwentyAtOnce_MakeOneChainWithoutGaps()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(index => Task.Run(
            () => _analyst.PostAsJsonAsync(Files, SyntheticFile.Body($"ZZ{index:000000}"), _cancellationToken), _cancellationToken)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        await AssertChainAsync(20);
    }

    [Fact]
    public async Task Create_AuditEntryCannotBeSaved_SavesNoFile()
    {
        await CreateAsync("ZZ000001");
        await Database.ExecuteAsync(
            _database, "ALTER TABLE audit_entries ADD CONSTRAINT synthetic_failure CHECK (sequence < 2) NOT VALID");

        await ProblemAssert.IsProblemAsync(
            await _analyst.PostAsJsonAsync(Files, SyntheticFile.Body(), _cancellationToken), HttpStatusCode.InternalServerError);

        await AssertRowsAsync(files: 1, entries: 1);
    }

    [Fact]
    public async Task CreateAndEdit_LastActionUnknownToThisBuild_AppendToIt()
    {
        var id = await CreateAsync("ZZ000001");

        await AppendUnknownActionAsync();
        await AssertStatusAsync(200, PutAsync(_analyst, id, version: 1));
        await AppendUnknownActionAsync();
        await CreateAsync("ZZ000002");

        Assert.Equal(
            "1:CustomerFileCreated,2:ActionOfANewerRelease,3:CustomerFileEdited,4:ActionOfANewerRelease,5:CustomerFileCreated",
            await Database.ScalarAsync<string>(_database,
                "SELECT string_agg(sequence || ':' || action, ',' ORDER BY sequence) FROM audit_entries"));
        Assert.Equal(4, await Database.ScalarAsync<long>(_database,
            "SELECT count(*) FROM audit_entries AS entry JOIN audit_entries AS last "
            + "ON last.sequence = entry.sequence - 1 AND last.hash = entry.previous_hash"));
    }

    [Theory]
    [InlineData("UPDATE audit_entries SET action = 'Other'")]
    [InlineData("DELETE FROM audit_entries")]
    [InlineData("TRUNCATE audit_entries")]
    [InlineData("TRUNCATE audit_entries, customer_files CASCADE")]
    public async Task AuditEntries_ChangedWithSql_IsRejected(string sql)
    {
        await CreateAsync("ZZ000001");

        var exception = await Assert.ThrowsAsync<PostgresException>(() => Database.ExecuteAsync(_database, sql));

        Assert.StartsWith("audit_entries is append-only", exception.MessageText, StringComparison.Ordinal);
        await AssertRowsAsync(files: 1, entries: 1);
    }

    [Fact]
    public async Task Chain_EntryChangedBehindTheTriggers_DoesNotVerify()
    {
        await CreateAsync("ZZ000001");
        await Database.ExecuteAsync(_database,
            "ALTER TABLE audit_entries DISABLE TRIGGER ALL; UPDATE audit_entries SET time = time + interval '1 microsecond'");

        var entry = Assert.Single(await StoredEntriesAsync());

        Assert.NotEqual(entry.Hash, entry.ComputeHash());
    }

    private static Uri Relative(string path) => new(path, UriKind.Relative);

    private static async Task AssertStatusAsync(int expected, Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        Assert.Equal(expected, (int)response.StatusCode);
    }

    private static void AssertJson(JsonObject expected, JsonObject actual) =>
        Assert.Equal(expected.ToJsonString(), actual.ToJsonString());

    private static async Task<JsonObject> ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var problem = JsonNode.Parse(await ProblemAssert.IsProblemAsync(response, status))!.AsObject();
        Assert.Equal(code, (string?)problem["code"]);
        return problem;
    }

    private HttpClient Client(string userId, params string[] roles) =>
        _factory.CreateClient().WithToken(TestTokens.Create(userId, roles: roles));

    private async Task<JsonObject> JsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonObject>(_cancellationToken))!;

    private async Task<JsonObject> GetAsync(string location)
    {
        using var response = await _analyst.GetAsync(Relative(location), _cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await JsonAsync(response);
    }

    private async Task<Guid> CreateAsync(string number)
    {
        using var response = await _analyst.PostAsJsonAsync(Files, SyntheticFile.Body(number), _cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (Guid)(await JsonAsync(response))["id"]!;
    }

    private Task<HttpResponseMessage> PutAsync(HttpClient client, Guid id, int version, string? number = null) =>
        client.PutAsJsonAsync($"{Files}/{id}", SyntheticFile.Body(number, version), _cancellationToken);

    // The hash only has to be a new one: this build cannot read the entry to verify it.
    private Task AppendUnknownActionAsync() => Database.ExecuteAsync(_database, """
        INSERT INTO audit_entries (sequence, time, actor_id, actor_roles, action, entity_type, entity_id, previous_hash, hash)
        SELECT sequence + 1, time, actor_id, actor_roles, 'ActionOfANewerRelease', 'Other', entity_id, hash, sha256(hash)
        FROM audit_entries ORDER BY sequence DESC LIMIT 1
        """);

    private async Task AssertRowsAsync(long files, long entries)
    {
        Assert.Equal(files, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM customer_files"));
        Assert.Equal(entries, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM audit_entries"));
    }

    private async Task<List<AuditEntry>> StoredEntriesAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<VeriTierDbContext>().AuditEntries.AsNoTracking()
            .OrderBy(entry => entry.Sequence).ToListAsync(_cancellationToken);
    }

    private async Task AssertChainAsync(int length)
    {
        var entries = await StoredEntriesAsync();
        Assert.Equal(Enumerable.Range(1, length).Select(value => (long)value), entries.Select(entry => entry.Sequence));
        var previous = new byte[32];
        foreach (var entry in entries)
        {
            Assert.Equal(previous, entry.PreviousHash);
            Assert.Equal(entry.ComputeHash(), entry.Hash);
            previous = entry.Hash;
        }
    }
}
