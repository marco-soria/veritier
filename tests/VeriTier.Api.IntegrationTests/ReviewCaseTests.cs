using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using VeriTier.Adapters.Persistence;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Cases through the api and their audit trail. Every test has its own database.</summary>
public sealed class ReviewCaseTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Files = "/api/v1/customer-files";
    private const string Cases = "/api/v1/cases";
    private const string Analyst = "00000000-0000-4000-8000-0000000000a1";
    private const string Reviewer = "00000000-0000-4000-8000-0000000000a2";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private string _database = null!;
    private ApiFactory _factory = null!;
    private HttpClient _analyst = null!;
    private HttpClient _reviewer = null!;
    private int _number;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CreateDatabaseAsync();
        _factory = new ApiFactory(_database);
        _analyst = Client(Analyst, "Analyst");
        _reviewer = Client(Reviewer, "Reviewer");
        using var admin = Client(Analyst, "Admin");
        await SendAsync(admin, HttpMethod.Post, "/api/v1/screening-lists", new { edition = "2026-12" }, 201);
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task WeakHit_StartedAndFoundFalse_IsDismissed()
    {
        var file = await SubmitAsync(WeakBody());
        var item = await GetAsync($"{Files}/{file}/case");
        Assert.Equal(("Open", "Standard", 0), ((string?)item["status"], (string?)item["tier"], (int)item["strongHits"]!));
        Assert.Equal((file, "Quiladran"), ((Guid)item["customerFileId"]!, (string?)item["givenName"]));
        var id = (Guid)item["id"]!;

        var before = await GetAsync($"{Cases}/{id}");
        Assert.Equal(("Open", 1, false, false), State(before));
        Assert.Equal("""{"givenName":"Quiladran","familyName":"Wexustra-Besomiro","dateOfBirth":"1990-02-03","nationality":"PE"}""",
            before["customer"]!.ToJsonString());
        // Its entry has a date of birth and no nationality.
        var hit = before["hits"]!.AsArray().Single(entry => (string?)entry!["reference"] == "PEP-0004")!;
        Assert.Equal(
            "Pep Quiladran Wexustra-Besomiro false 1972-12-19 [] Weak false false null null",
            string.Join(' ', hit["kind"], hit["name"], hit["isMainName"]!.ToJsonString(), hit["dateOfBirth"],
                hit["nationalities"]!.ToJsonString(), hit["strength"], hit["sameDateOfBirth"]!.ToJsonString(),
                hit["sameNationality"]!.ToJsonString(), hit["finding"]?.ToJsonString() ?? "null", hit["reason"]?.ToJsonString() ?? "null"));

        var started = await SendAsync(_analyst, HttpMethod.Post, $"{Cases}/{id}/start", new { version = 1 }, 200);
        Assert.Equal($$"""{"id":"{{id}}","status":"InProgress","version":2,"outcome":null}""", started.ToJsonString());
        Assert.Equal(("InProgress", 2, true, false), State(await GetAsync($"{Cases}/{id}")));
        Assert.Equal(("InProgress", 2, false, false), State(await GetAsync($"{Cases}/{id}", _reviewer)));

        var finished = await SendAsync(_reviewer, HttpMethod.Post, $"{Cases}/{id}/findings", Findings(before, 2), 200);
        Assert.Equal($$"""{"id":"{{id}}","status":"Dismissed","version":3,"outcome":"Dismissed"}""", finished.ToJsonString());
        var after = await GetAsync($"{Cases}/{id}");
        Assert.Equal(("Dismissed", 3, true, false), State(after));
        Assert.All(after["hits"]!.AsArray(), entry => Assert.Equal(
            ("FalsePositive", "DifferentName"), ((string?)entry!["finding"], (string?)entry["reason"])));
        Assert.Equal(("Dismissed", 3, false, true), State(await GetAsync($"{Cases}/{id}", _reviewer)));

        // The file and its tier are as they were.
        Assert.Equal(("Submitted", "Standard", 2), await FileAsync(file));
        Assert.Equal(
            $"ReviewCaseOpened:-:Open:{Analyst},ReviewCaseStarted:Open:InProgress:{Analyst},ReviewCaseFinished:InProgress:Dismissed:{Reviewer}",
            await Database.ScalarAsync<string>(_database, """
                SELECT string_agg(concat_ws(':', action, coalesce(state_before, '-'), state_after, actor_id), ',' ORDER BY sequence)
                FROM audit_entries WHERE entity_type = 'ReviewCase'
                """));
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
    }

    [Fact]
    public async Task StrongHit_FoundFalse_IsStillEscalated()
    {
        var id = await StartedAsync(StrongBody());
        var details = await GetAsync($"{Cases}/{id}");
        Assert.Equal("Strong", (string?)details["hits"]![0]!["strength"]);

        var finished = await SendAsync(_analyst, HttpMethod.Post, $"{Cases}/{id}/findings", Findings(details, 2), 200);

        Assert.Equal("Escalated", (string?)finished["outcome"]);
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
    }

    [Fact]
    public async Task EnhancedWithoutHits_EmptyFindings_IsEscalated()
    {
        var id = await StartedAsync(PepBody());
        Assert.Empty((await GetAsync($"{Cases}/{id}"))["hits"]!.AsArray());

        var finished = await SendAsync(
            _analyst, HttpMethod.Post, $"{Cases}/{id}/findings", new { version = 2, findings = Array.Empty<object>() }, 200);

        Assert.Equal("Escalated", (string?)finished["outcome"]);
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
    }

    [Fact]
    public async Task Refusals_EachReason_GiveACodeAndChangeNothing()
    {
        var file = await SubmitAsync(StrongBody());
        var id = await CaseOfAsync(file);
        var details = await GetAsync($"{Cases}/{id}");
        await RefusedAsync($"{id}/findings", Findings(details, 1), 409, "case_not_in_progress");
        await RefusedAsync($"{id}/start", new { version = 2 }, 409, "stale_version");
        Assert.Equal("version required", Errors(await RefusedAsync($"{id}/start", new { }, 400, "invalid_fields")));
        await RefusedAsync($"{Guid.CreateVersion7()}/start", new { version = 1 }, 404, "case_not_found");
        await SendAsync(_analyst, HttpMethod.Post, $"{Cases}/{id}/start", new { version = 1 }, 200);
        await RefusedAsync($"{id}/start", new { version = 2 }, 409, "case_not_open");
        await RefusedAsync($"{id}/findings", Findings(details, 1), 409, "stale_version");
        await RefusedAsync($"{Guid.CreateVersion7()}/findings", Findings(details, 2), 404, "case_not_found");

        const string reference = "PEP-0033";
        Assert.Equal("version required,findings required", Errors(await RefusedAsync($"{id}/findings", new { }, 400, "invalid_fields")));
        Assert.Equal("findings required", await FindingErrorsAsync());
        Assert.Equal("findings[0].reference required,findings[0].finding required", await FindingErrorsAsync((object?)null));
        Assert.Equal("findings[0].finding invalid,findings[0].reason invalid",
            await FindingErrorsAsync(new { reference, finding = "synthetic", reason = "1" }));
        Assert.Equal("findings[0].reason required", await FindingErrorsAsync(new { reference, finding = "FalsePositive" }));
        Assert.Equal("findings[0].reason same_value",
            await FindingErrorsAsync(new { reference, finding = "FalsePositive", reason = "DifferentDateOfBirth" }));
        Assert.Equal("findings[1].reference invalid",
            await FindingErrorsAsync(new { reference, finding = "Unclear" }, new { reference = "Velumeplo", finding = "Unclear" }));
        await RefusedAsync($"{id}/findings", new { version = 2, findings = "synthetic" }, 400, "malformed_request");

        Assert.Equal(("InProgress", 2, true, false), State(await GetAsync($"{Cases}/{id}")));
        await SendAsync(_analyst, HttpMethod.Post, $"{Cases}/{id}/findings", Findings(details, 2), 200);
        await RefusedAsync($"{id}/findings", Findings(details, 3), 409, "case_not_in_progress");
        await RefusedAsync($"{id}/start", new { version = 3 }, 409, "case_not_open");
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));

        async Task<string> FindingErrorsAsync(params object?[] findings) =>
            Errors(await RefusedAsync($"{id}/findings", new { version = 2, findings }, 400, "invalid_fields"));
    }

    [Fact]
    public async Task Finish_ReasonAboutAValueThatTheListDoesNotHave_IsRefused()
    {
        var id = await StartedAsync(WeakBody());
        var findings = Findings(await GetAsync($"{Cases}/{id}"), 2, "DifferentNationality");

        var problem = await RefusedAsync($"{id}/findings", findings, 400, "invalid_fields");

        Assert.Contains("reason not_on_the_list", Errors(problem), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Start_TwiceAtOnce_OneWinsAndTheOtherIsStale(bool samePerson)
    {
        var id = await CaseOfAsync(await SubmitAsync(StrongBody()));

        await AssertOneWinsAsync($"{Cases}/{id}/start", new { version = 1 }, samePerson);

        Assert.Equal("2:1", await Database.ScalarAsync<string>(_database,
            "SELECT version || ':' || (SELECT count(*) FROM audit_entries WHERE action = 'ReviewCaseStarted') FROM review_cases"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Finish_TwiceAtOnce_OneWinsAndTheOtherIsStale(bool withHits)
    {
        var id = await StartedAsync(withHits ? StrongBody() : PepBody());

        await AssertOneWinsAsync($"{Cases}/{id}/findings", Findings(await GetAsync($"{Cases}/{id}"), 2), samePerson: false);

        Assert.Equal("3:1", await Database.ScalarAsync<string>(_database,
            "SELECT version || ':' || (SELECT count(*) FROM audit_entries WHERE action = 'ReviewCaseFinished') FROM review_cases"));
    }

    [Theory]
    [InlineData("UPDATE review_case_findings SET finding = 'Unclear', reason = NULL", "case without entry")]
    [InlineData("UPDATE review_case_findings SET reason = 'DifferentNationality'", "case without entry")]
    [InlineData("DELETE FROM review_case_findings", "case without entry")]
    [InlineData("UPDATE review_cases SET outcome = 'Escalated'", "outcome")]
    [InlineData("UPDATE review_cases SET outcome = 'Escalated'", "case without entry")]
    [InlineData("UPDATE review_cases SET status = 'Approved'", "state")]
    [InlineData($"UPDATE review_cases SET started_by = '{Reviewer}'", "starter")]
    [InlineData($"UPDATE review_cases SET finished_by = '{Reviewer}'", "finisher")]
    [InlineData("UPDATE review_cases SET opened_at = opened_at + interval '1 second'", "opening")]
    [InlineData("DELETE FROM review_case_findings; DELETE FROM review_cases", "missing case")]
    [InlineData("DELETE FROM review_case_findings; DELETE FROM review_cases", "entry without case")]
    public async Task Check_CaseChangedInTheDatabase_IsFound(string sql, string problem)
    {
        var id = await StartedAsync(WeakBody());
        await SendAsync(
            _analyst, HttpMethod.Post, $"{Cases}/{id}/findings", Findings(await GetAsync($"{Cases}/{id}"), 2), 200);
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));

        await Database.ExecuteAsync(_database, sql);

        Assert.Contains(await AuditCheck.RunAsync(_factory.Services), found => found.StartsWith(problem, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null, 401, 401)]
    [InlineData("", 200, 403)]
    [InlineData("Analyst", 200, 200)]
    [InlineData("Reviewer", 200, 200)]
    [InlineData("Admin", 200, 403)]
    public async Task Endpoints_EachRole_ReadOrWorkAsAllowed(string? roles, int read, int work)
    {
        var file = await SubmitAsync(StrongBody());
        var id = await CaseOfAsync(file);
        var findings = Findings(await GetAsync($"{Cases}/{id}"), 2);
        using var client = roles is null
            ? _factory.CreateClient()
            : Client(Analyst, roles.Split(',', StringSplitOptions.RemoveEmptyEntries));

        await SendAsync(client, HttpMethod.Post, $"{Cases}/{id}/start", new { version = 1 }, work);
        if (work != 200)
        {
            await SendAsync(_analyst, HttpMethod.Post, $"{Cases}/{id}/start", new { version = 1 }, 200);
        }

        await SendAsync(client, HttpMethod.Post, $"{Cases}/{id}/findings", findings, work);
        await SendAsync(client, HttpMethod.Get, Cases, null, read);
        await SendAsync(client, HttpMethod.Get, $"{Cases}/{id}", null, read);
        await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/case", null, read);
    }

    [Fact]
    public async Task Queue_FiltersAndPages_IsOldestFirst()
    {
        var first = await CaseOfAsync(await SubmitAsync(StrongBody()));
        var second = await CaseOfAsync(await SubmitAsync(PepBody()));
        var clean = await SubmitAsync(Body());
        await SendAsync(_analyst, HttpMethod.Post, $"{Cases}/{second}/start", new { version = 1 }, 200);

        Assert.Equal(new[] { first, second }, await IdsAsync(""));
        Assert.Equal(new[] { first }, await IdsAsync("?status=Open"));
        Assert.Equal(new[] { second }, await IdsAsync("?status=InProgress"));
        Assert.Empty(await IdsAsync("?status=Approved"));
        Assert.Equal(new[] { second }, await IdsAsync($"?after={first}"));
        Assert.Equal("status invalid", Errors(await SendAsync(_analyst, HttpMethod.Get, $"{Cases}?status=open", null, 400)));
        Assert.Equal("case_not_found",
            (string?)(await SendAsync(_analyst, HttpMethod.Get, $"{Files}/{clean}/case", null, 404))["code"]);
        await SendAsync(_analyst, HttpMethod.Get, $"{Cases}/{clean}", null, 404);

        // One more than a page, as copies of the second case.
        await Database.ExecuteAsync(_database, $"""
            ALTER TABLE review_cases DROP CONSTRAINT fk_review_cases_risk_assessments_risk_assessment_id;
            DROP INDEX ix_review_cases_risk_assessment_id;
            INSERT INTO review_cases (id, customer_file_id, risk_assessment_id, status, version, opened_at)
            SELECT ('ffffffff-0000-7000-8000-' || lpad(number::text, 12, '0'))::uuid, customer_file_id, risk_assessment_id, 'Open', 1, opened_at
            FROM review_cases, generate_series(1, 50) AS number WHERE id = '{first}'
            """);
        var page = await GetAsync($"{Cases}?status=Open");
        Assert.Equal(50, page["items"]!.AsArray().Count);
        Assert.Equal(["ffffffff-0000-7000-8000-000000000050"],
            (await IdsAsync($"?status=Open&after={page["next"]}")).Select(id => id.ToString()));

        async Task<Guid[]> IdsAsync(string query) =>
            [.. (await GetAsync($"{Cases}{query}"))["items"]!.AsArray().Select(item => (Guid)item!["id"]!)];
    }

    private static JsonObject Body(string given = "Zyxwina", string family = "Testperson", string born = "1990-02-03")
    {
        var body = SyntheticFile.Body(givenName: given);
        body["familyName"] = family;
        body["dateOfBirth"] = born;
        return body;
    }

    /// <summary>PEP-0033 with its date of birth and nationality.</summary>
    private static JsonObject StrongBody() => Body("Velumeplo", "Oskustra", "1964-05-28");

    /// <summary>The second name of PEP-0004, whose entry has no nationality, and another date of birth.</summary>
    private static JsonObject WeakBody() => Body("Quiladran", "Wexustra-Besomiro");

    /// <summary>Enhanced without a hit.</summary>
    private static JsonObject PepBody()
    {
        var body = Body();
        body["isPoliticallyExposed"] = true;
        return body;
    }

    /// <summary>The same false positive for every hit of the case.</summary>
    private static JsonObject Findings(JsonObject details, int version, string reason = "DifferentName") => new()
    {
        ["version"] = version,
        ["findings"] = new JsonArray([.. details["hits"]!.AsArray().Select(hit => new JsonObject
        {
            ["reference"] = (string?)hit!["reference"],
            ["finding"] = "FalsePositive",
            ["reason"] = reason,
        })]),
    };

    private static (string? Status, int Version, bool StartedByYou, bool FinishedByYou) State(JsonObject details) =>
        ((string?)details["status"], (int)details["version"]!, (bool)details["startedByYou"]!, (bool)details["finishedByYou"]!);

    private static string Errors(JsonObject problem) =>
        string.Join(',', problem["errors"]!.AsArray().Select(error => $"{error!["field"]} {error["code"]}"));

    private HttpClient Client(string userId, params string[] roles) =>
        _factory.CreateClient().WithToken(TestTokens.Create(userId, roles: roles));

    /// <summary>No answer has a user id.</summary>
    private async Task<JsonObject> SendAsync(HttpClient client, HttpMethod method, string path, object? body, int expected)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        using var response = await client.SendAsync(request, _cancellationToken);
        var text = await response.Content.ReadAsStringAsync(_cancellationToken);
        Assert.Equal((HttpStatusCode)expected, response.StatusCode);
        Assert.DoesNotContain(Analyst, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Reviewer, text, StringComparison.OrdinalIgnoreCase);
        return text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject();
    }

    private Task<JsonObject> GetAsync(string path, HttpClient? client = null) =>
        SendAsync(client ?? _analyst, HttpMethod.Get, path, null, 200);

    private async Task<JsonObject> RefusedAsync(string path, object body, int status, string code)
    {
        var problem = await SendAsync(_analyst, HttpMethod.Post, $"{Cases}/{path}", body, status);
        Assert.Equal(code, (string?)problem["code"]);
        return problem;
    }

    private async Task<Guid> CreateAsync(JsonObject body)
    {
        body["documentNumber"] = $"ZZ{++_number:000000}";
        return (Guid)(await SendAsync(_analyst, HttpMethod.Post, Files, body, 201))["id"]!;
    }

    private async Task<Guid> SubmitAsync(JsonObject body)
    {
        var id = await CreateAsync(body);
        await SendAsync(_analyst, HttpMethod.Post, $"{Files}/{id}/submission", new { version = 1 }, 200);
        return id;
    }

    private async Task<Guid> CaseOfAsync(Guid file) => (Guid)(await GetAsync($"{Files}/{file}/case"))["id"]!;

    private async Task<Guid> StartedAsync(JsonObject body)
    {
        var id = await CaseOfAsync(await SubmitAsync(body));
        await SendAsync(_analyst, HttpMethod.Post, $"{Cases}/{id}/start", new { version = 1 }, 200);
        return id;
    }

    private async Task<(string?, string?, int)> FileAsync(Guid id)
    {
        var file = await GetAsync($"{Files}/{id}");
        return ((string?)file["status"], (string?)file["tier"], (int)file["version"]!);
    }

    private async Task AssertOneWinsAsync(string path, object body, bool samePerson)
    {
        var other = samePerson ? _analyst : _reviewer;
        // A JsonObject belongs to one request.
        var json = System.Text.Json.JsonSerializer.Serialize(body);

        var responses = await Database.RaceAsync(_database, UnitOfWork.AdvisoryLockKey, () => PostAsync(_analyst), () => PostAsync(other));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var refused = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("stale_version", (string?)(await refused.Content.ReadFromJsonAsync<JsonObject>(_cancellationToken))!["code"]);
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));

        Task<HttpResponseMessage> PostAsync(HttpClient client) => client.PostAsync(
            new Uri(path, UriKind.Relative), new StringContent(json, System.Text.Encoding.UTF8, "application/json"), _cancellationToken);
    }
}
