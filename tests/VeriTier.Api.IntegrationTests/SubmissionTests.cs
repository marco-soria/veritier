using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VeriTier.Adapters.Persistence;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Submission, its explanation and its evidence. Every test has its own database.</summary>
public sealed class SubmissionTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Files = "/api/v1/customer-files";
    private const string Lists = "/api/v1/screening-lists";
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
    public async Task Submit_FileOnTheList_IsEnhancedWithItsExplanation()
    {
        await PublishAsync();
        var id = await CreateAsync(Match());

        using var response = await SubmitAsync(_reviewer, id, 1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var file = await JsonAsync(response);
        Assert.Equal(("Submitted", 2, "Enhanced", 40),
            ((string?)file["status"], (int)file["version"]!, (string?)file["tier"], (int)file["points"]!));
        Assert.Equal(file.ToJsonString(), (await GetAsync($"{Files}/{id}")).ToJsonString());
        var item = (await GetAsync(Files))["items"]!.AsArray().Single()!;
        Assert.Equal(("Enhanced", 40), ((string?)item["tier"], (int)item["points"]!));

        var assessment = await GetAsync($"{Files}/{id}/assessment");
        Assert.Equal(("Enhanced", 40, 1), ((string?)assessment["tier"], (int)assessment["points"]!, (int)assessment["policyVersion"]!));
        Assert.Equal("""["StrongHit"]""", assessment["rules"]!.ToJsonString());
        Assert.Equal(
            [
                "Occupation Retired 0", "ExpectedMonthlyVolume Under1000 0", "SourceOfFunds Pension 0",
                "VolumeDoesNotFitOccupation No 0", "CountryRisk Standard 0", "LivesOutsideNationality Yes 5",
                "PoliticallyExposed No 0", "Screening StrongHit 35",
            ],
            assessment["contributions"]!.AsArray().Select(row => $"{row!["factor"]} {row["value"]} {row["points"]}"));
        var run = assessment["run"]!;
        Assert.Equal((1, 2, 0.88m), ((int)run["listNumber"]!, (int)run["ruleVersion"]!, (decimal)run["threshold"]!));
        var hit = run["hits"]!.AsArray().Single()!;
        Assert.Equal("PEP-0033 Pep Velumeplo Oskustra Strong true true true", string.Join(' ',
            hit["reference"], hit["kind"], hit["name"], hit["strength"], hit["isMainName"]!.ToJsonString(),
            hit["sameDateOfBirth"]!.ToJsonString(), hit["sameNationality"]!.ToJsonString()));
        Assert.Equal(1m, (decimal)hit["score"]!);

        // The submitter is a preparer, and is recorded with the time.
        Assert.Equal($"{Analyst},{Reviewer}", await Database.ScalarAsync<string>(
            _database, "SELECT string_agg(user_id::text, ',' ORDER BY user_id) FROM customer_file_preparers"));
        Assert.True(await Database.ScalarAsync<bool>(
            _database, $"SELECT submitted_by = '{Reviewer}' AND submitted_at = updated_at FROM customer_files"));
        Assert.Equal("CustomerFileSubmitted:Draft:Submitted:2:1:1:32", await Database.ScalarAsync<string>(_database,
            "SELECT concat_ws(':', action, state_before, state_after, format, list_version, policy_version, length(evidence_hash)) "
            + "FROM audit_entries WHERE sequence = 3"));
        // The case has its own entry, by the same user at the same time.
        Assert.Equal($"ReviewCaseOpened:ReviewCase:Open:{Reviewer}", await Database.ScalarAsync<string>(_database,
            "SELECT concat_ws(':', opened.action, opened.entity_type, opened.state_before, opened.state_after, opened.actor_id) "
            + "FROM audit_entries AS opened JOIN audit_entries AS submitted ON submitted.sequence = 3 AND submitted.time = opened.time "
            + "JOIN review_cases ON review_cases.id = opened.entity_id WHERE opened.sequence = 4 AND opened.evidence_hash IS NULL"));
        await AssertChainAsync(4);
    }

    /// <summary>The second name of PEP-0004, whose entry has no nationality, and another date of birth.</summary>
    [Fact]
    public async Task Submit_OtherNameWithoutCorroboration_IsAWeakHitAndStandard()
    {
        await PublishAsync();
        var id = await CreateAsync(Match("Quiladran", "Wexustra-Besomiro", "1990-02-03"));

        await AssertStatusAsync(200, SubmitAsync(_analyst, id, 1));

        var assessment = await GetAsync($"{Files}/{id}/assessment");
        Assert.Equal(("Standard", 20), ((string?)assessment["tier"], (int)assessment["points"]!));
        Assert.Equal("""["WeakHit"]""", assessment["rules"]!.ToJsonString());
        var hit = assessment["run"]!["hits"]!.AsArray().Single(item => (string?)item!["reference"] == "PEP-0004")!;
        Assert.Equal(("Quiladran Wexustra-Besomiro", false, "Weak"),
            ((string?)hit["name"], (bool)hit["isMainName"]!, (string?)hit["strength"]));
    }

    [Fact]
    public async Task Submit_CleanFile_IsSimplifiedWithoutHits()
    {
        await PublishAsync();
        var id = await CreateAsync(SyntheticFile.Body());
        var draft = await GetAsync($"{Files}/{id}");
        Assert.True(draft.ContainsKey("tier") && draft["tier"] is null && draft.ContainsKey("points") && draft["points"] is null);
        await ProblemAsync(
            await _analyst.GetAsync(Relative($"{Files}/{id}/assessment"), _cancellationToken),
            HttpStatusCode.NotFound, "assessment_not_found");

        await AssertStatusAsync(200, SubmitAsync(_analyst, id, 1));

        var assessment = await GetAsync($"{Files}/{id}/assessment");
        Assert.Equal(("Simplified", 5, "[]", "[]"), ((string?)assessment["tier"], (int)assessment["points"]!,
            assessment["rules"]!.ToJsonString(), assessment["run"]!["hits"]!.ToJsonString()));
        Assert.Equal(0, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM review_cases"));
        await AssertChainAsync(3);
    }

    [Fact]
    public async Task Submit_InventedCountry_StoresTheRiskAndItsCausesButNotTheCountry()
    {
        await PublishAsync();
        var body = SyntheticFile.Body();
        body["nationality"] = "XY";
        body["documentIssuingCountry"] = "XY";
        var id = await CreateAsync(body);

        await AssertStatusAsync(200, SubmitAsync(_analyst, id, 1));

        var assessment = await GetAsync($"{Files}/{id}/assessment");
        Assert.Equal("""["HighRiskCountry"]""", assessment["rules"]!.ToJsonString());
        Assert.Equal(
            """{"factor":"CountryRisk","value":"High","causes":["Nationality","DocumentIssuingCountry"],"points":30}""",
            assessment["contributions"]!.AsArray()[4]!.ToJsonString());
        Assert.False(await Database.ScalarAsync<bool>(
            _database, "SELECT EXISTS (SELECT 1 FROM risk_contributions AS stored WHERE stored::text LIKE '%XY%')"));
    }

    [Fact]
    public async Task Submit_Refused_GivesItsCodeAndWritesNothing()
    {
        var id = await CreateAsync(SyntheticFile.Body());
        await ProblemAsync(await SubmitAsync(_analyst, id, 1), HttpStatusCode.Conflict, "no_screening_list");
        await PublishAsync();

        await ProblemAsync(
            await SubmitAsync(_analyst, Guid.CreateVersion7(), 1), HttpStatusCode.NotFound, "customer_file_not_found");
        await ProblemAsync(await SubmitAsync(_analyst, id, 2), HttpStatusCode.Conflict, "stale_version");
        var missing = await ProblemAsync(await SubmitAsync(_analyst, id, null), HttpStatusCode.BadRequest, "invalid_fields");
        Assert.Equal("""[{"field":"version","code":"required"}]""", missing["errors"]!.ToJsonString());

        // A draft from a release that did not check it.
        await Database.ExecuteAsync(_database, "UPDATE customer_files SET given_name = U&'\\02BC', family_name = U&'\\3164'");
        var names = await ProblemAsync(await SubmitAsync(_analyst, id, 1), HttpStatusCode.BadRequest, "invalid_fields");
        Assert.Equal(
            """[{"field":"givenName","code":"invalid"},{"field":"familyName","code":"invalid"}]""", names["errors"]!.ToJsonString());
        await AssertSubmittedAsync(0);
        await AssertChainAsync(2);

        await Database.ExecuteAsync(_database, "UPDATE customer_files SET given_name = 'Zyxwina', family_name = 'Testperson'");
        await AssertStatusAsync(200, SubmitAsync(_analyst, id, 1));
        await ProblemAsync(await SubmitAsync(_analyst, id, 2), HttpStatusCode.Conflict, "not_a_draft");
        await ProblemAsync(
            await _analyst.PutAsJsonAsync($"{Files}/{id}", SyntheticFile.Body(version: 2), _cancellationToken),
            HttpStatusCode.Conflict, "not_a_draft");
        await AssertSubmittedAsync(1);
        await AssertChainAsync(3);
    }

    [Fact]
    public async Task Save_NameWithNothingToCompare_IsInvalidOnBothNames()
    {
        var body = SyntheticFile.Body(givenName: "\u02BC");
        body["familyName"] = "\u3164";

        var problem = await ProblemAsync(
            await _analyst.PostAsJsonAsync(Files, body, _cancellationToken), HttpStatusCode.BadRequest, "invalid_fields");

        Assert.Equal(
            """[{"field":"givenName","code":"invalid"},{"field":"familyName","code":"invalid"}]""", problem["errors"]!.ToJsonString());
        body["familyName"] = "Testperson";
        await AssertStatusAsync(201, _analyst.PostAsJsonAsync(Files, body, _cancellationToken));
    }

    [Theory]
    [InlineData("customer_files", "status <> 'Submitted'")]
    [InlineData("customer_file_preparers", $"user_id <> '{Reviewer}'")]
    [InlineData("screening_runs", "list_number < 1")]
    [InlineData("screening_run_hits", "reference <> 'PEP-0033'")]
    [InlineData("risk_assessments", "points < 0")]
    [InlineData("risk_contributions", "position < 7")]
    [InlineData("review_cases", "status <> 'Open'")]
    [InlineData("audit_entries", "action <> 'CustomerFileSubmitted'")]
    [InlineData("audit_entries", "action <> 'ReviewCaseOpened'")]
    public async Task Submit_OnePartCannotBeSaved_SavesNothing(string table, string check)
    {
        await PublishAsync();
        var id = await CreateAsync(Match());
        await Database.ExecuteAsync(_database, $"ALTER TABLE {table} ADD CONSTRAINT synthetic_failure CHECK ({check})");

        await ProblemAssert.IsProblemAsync(await SubmitAsync(_reviewer, id, 1), HttpStatusCode.InternalServerError);

        await AssertSubmittedAsync(0);
        Assert.Equal("Draft:1:1", await Database.ScalarAsync<string>(_database,
            "SELECT concat_ws(':', status, version, (SELECT count(*) FROM customer_file_preparers)) FROM customer_files"));
        Assert.Equal(0, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM review_cases"));
        await AssertChainAsync(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Submit_TwiceAtOnce_OneWinsAndTheOtherIsStale(bool samePerson)
    {
        await PublishAsync();
        var id = await CreateAsync(Match());

        var responses = await Database.RaceAsync(_database, UnitOfWork.AdvisoryLockKey,
            () => SubmitAsync(_reviewer, id, 1),
            () => SubmitAsync(samePerson ? _reviewer : _analyst, id, 1));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        await ProblemAsync(
            Assert.Single(responses, response => response.StatusCode != HttpStatusCode.OK), HttpStatusCode.Conflict, "stale_version");
        await AssertSubmittedAsync(1);
        await AssertChainAsync(4);
    }

    [Fact]
    public async Task Submit_AgainstAnEdit_OneWinsAndTheOtherIsStale()
    {
        await PublishAsync();
        var id = await CreateAsync(Match());

        var responses = await Database.RaceAsync(_database, UnitOfWork.AdvisoryLockKey,
            () => SubmitAsync(_reviewer, id, 1),
            () => _analyst.PutAsJsonAsync($"{Files}/{id}", SyntheticFile.Body(version: 1), _cancellationToken));

        var submitted = responses[0].StatusCode == HttpStatusCode.OK;
        Assert.Equal(HttpStatusCode.OK, responses[submitted ? 0 : 1].StatusCode);
        await ProblemAsync(responses[submitted ? 1 : 0], HttpStatusCode.Conflict, "stale_version");
        await AssertSubmittedAsync(submitted ? 1 : 0);
        Assert.Equal(submitted ? "Submitted Velumeplo" : "Draft Zyxwina", await Database.ScalarAsync<string>(
            _database, "SELECT status || ' ' || given_name FROM customer_files"));
        await AssertChainAsync(submitted ? 4 : 3);
    }

    [Theory]
    [InlineData(null, 401, 401)]
    [InlineData("", 200, 403)]
    [InlineData("Analyst", 200, 200)]
    [InlineData("Reviewer", 200, 200)]
    [InlineData("Admin", 200, 403)]
    public async Task Endpoints_EachRole_ReadOrSubmitAsAllowed(string? roles, int read, int submit)
    {
        await PublishAsync();
        var submitted = await CreateAsync(SyntheticFile.Body("ZZ000001"));
        await AssertStatusAsync(200, SubmitAsync(_analyst, submitted, 1));
        var draft = await CreateAsync(SyntheticFile.Body("ZZ000002"));
        using var client = roles is null
            ? _factory.CreateClient()
            : Client(Analyst, roles.Split(',', StringSplitOptions.RemoveEmptyEntries));

        await AssertStatusAsync(submit, SubmitAsync(client, draft, 1));
        await AssertStatusAsync(read, client.GetAsync(Relative($"{Files}/{submitted}/assessment"), _cancellationToken));
        await AssertStatusAsync(read, client.GetAsync(Relative("/api/v1/risk-policy"), _cancellationToken));
    }

    [Fact]
    public async Task RiskPolicy_Read_HasEveryFactorTierRuleAndCountry()
    {
        var policy = await GetAsync("/api/v1/risk-policy");

        Assert.Equal(RiskPolicy.Version, (int)policy["version"]!);
        Assert.Equal(RiskPolicy.Factors.Count, policy["factors"]!.AsArray().Count);
        Assert.Equal("""{"value":"Retired","points":0}""", policy["factors"]![0]!["values"]![1]!.ToJsonString());
        Assert.Equal("""{"tier":"Standard","fromPoints":30,"reviewEveryMonths":24}""", policy["tiers"]![1]!.ToJsonString());
        Assert.Equal("""{"rule":"WeakHit","lowestTier":"Standard"}""", policy["rules"]![3]!.ToJsonString());
        Assert.Equal("""[{"code":"XV","risk":"Increased"},{"code":"XY","risk":"High"}]""", policy["countries"]!.ToJsonString());
    }

    /// <summary>
    /// The release of VT-D-084 knows neither the new columns nor format 2. After a rollback to it, its rows go into this
    /// schema and its entries of format 1 follow entries of format 2.
    /// </summary>
    [Fact]
    public async Task Chain_OlderReleaseWritesAfterFormat2_StillVerifies()
    {
        await AppendFormat1Async(Guid.CreateVersion7());
        await PublishAsync();
        var submitted = await CreateAsync(Match());
        await AssertStatusAsync(200, SubmitAsync(_analyst, submitted, 1));

        // A file as that release inserts it.
        var older = Guid.CreateVersion7();
        await Database.ExecuteAsync(_database, $"""
            INSERT INTO customer_files (id, status, version, given_name, family_name, date_of_birth, nationality,
                country_of_residence, document_type, document_issuing_country, document_fingerprint, document_last4, occupation,
                expected_monthly_volume_usd, source_of_funds, is_politically_exposed, created_at, updated_at)
            SELECT '{older}', 'Draft', 1, 'Olderina', 'Testperson', date_of_birth, nationality, country_of_residence,
                document_type, document_issuing_country, sha256('older'), document_last4, occupation, expected_monthly_volume_usd,
                source_of_funds, is_politically_exposed, created_at, updated_at
            FROM customer_files
            """);
        await AppendFormat1Async(older);
        await AssertStatusAsync(200, SubmitAsync(_analyst, older, 1));

        Assert.Equal("1,2,2,2,2,1,2", await Database.ScalarAsync<string>(
            _database, "SELECT string_agg(format::text, ',' ORDER BY sequence) FROM audit_entries"));
        await AssertChainAsync(7);
    }

    [Theory]
    [InlineData("UPDATE screening_run_hits SET sorted_text = 0.8800")]
    [InlineData("UPDATE screening_run_hits SET same_date_of_birth = false")]
    [InlineData("DELETE FROM screening_run_hits")]
    [InlineData("UPDATE risk_contributions SET points = 0 WHERE position = 7")]
    [InlineData("UPDATE risk_assessments SET tier = 'Simplified'")]
    [InlineData("UPDATE risk_assessments SET rules = '{}'")]
    public async Task Evidence_ChangedInTheDatabase_NoLongerMatchesTheAuditTrail(string sql)
    {
        await PublishAsync();
        var id = await CreateAsync(Match());
        await AssertStatusAsync(200, SubmitAsync(_analyst, id, 1));
        Assert.True(await HasEvidenceAsync(id));

        await Database.ExecuteAsync(_database, sql);

        Assert.False(await HasEvidenceAsync(id));
        await AssertChainAsync(4);
    }

    [Fact]
    public async Task Evidence_MovedToAnotherFile_MatchesNeither()
    {
        await PublishAsync();
        var risky = await CreateAsync(Match());
        var clean = await CreateAsync(SyntheticFile.Body());
        await AssertStatusAsync(200, SubmitAsync(_analyst, risky, 1));
        await AssertStatusAsync(200, SubmitAsync(_analyst, clean, 1));

        await Database.ExecuteAsync(_database, $"""
            UPDATE risk_assessments SET customer_file_id = CASE customer_file_id WHEN '{risky}' THEN '{clean}'::uuid ELSE '{risky}'::uuid END;
            UPDATE screening_runs SET customer_file_id = CASE customer_file_id WHEN '{risky}' THEN '{clean}'::uuid ELSE '{risky}'::uuid END;
            """);

        Assert.False(await HasEvidenceAsync(risky));
        Assert.False(await HasEvidenceAsync(clean));
    }

    private static Uri Relative(string path) => new(path, UriKind.Relative);

    /// <summary>PEP-0033 of the edition, with its date of birth and nationality. The name is invented.</summary>
    private static JsonObject Match(string given = "Velumeplo", string family = "Oskustra", string born = "1964-05-28")
    {
        var body = SyntheticFile.Body("ZZ777777", givenName: given);
        body["familyName"] = family;
        body["dateOfBirth"] = born;
        return body;
    }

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

    private HttpClient Client(string userId, params string[] roles) =>
        _factory.CreateClient().WithToken(TestTokens.Create(userId, roles: roles));

    private async Task PublishAsync()
    {
        using var admin = Client(Analyst, "Admin");
        await AssertStatusAsync(201, admin.PostAsJsonAsync(Lists, new { edition = "2026-12" }, _cancellationToken));
    }

    private async Task<Guid> CreateAsync(JsonObject body)
    {
        using var response = await _analyst.PostAsJsonAsync(Files, body, _cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (Guid)(await JsonAsync(response))["id"]!;
    }

    private Task<HttpResponseMessage> SubmitAsync(HttpClient client, Guid id, int? version) =>
        client.PostAsJsonAsync($"{Files}/{id}/submission", new { version }, _cancellationToken);

    private async Task<JsonObject> JsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonObject>(_cancellationToken))!;

    private async Task<JsonObject> GetAsync(string path)
    {
        using var response = await _analyst.GetAsync(Relative(path), _cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await JsonAsync(response);
    }

    /// <summary>The check of ADR-0014: the evidence of the assessment, among the audit entries of that file.</summary>
    private async Task<bool> HasEvidenceAsync(Guid fileId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<VeriTierDbContext>();
        var assessment = await database.RiskAssessments.AsNoTracking()
            .SingleAsync(item => item.CustomerFileId == fileId, _cancellationToken);
        var run = await database.ScreeningRuns.AsNoTracking()
            .SingleAsync(item => item.Id == assessment.ScreeningRunId, _cancellationToken);
        var evidence = AssessmentEvidence.ComputeHash(run, assessment);
        return await database.AuditEntries.AsNoTracking()
            .AnyAsync(entry => entry.EntityId == fileId && entry.EvidenceHash == evidence, _cancellationToken);
    }

    private async Task AssertSubmittedAsync(long count) => Assert.Equal(
        string.Join(',', Enumerable.Repeat(count, 4)),
        await Database.ScalarAsync<string>(_database, """
            SELECT concat_ws(',',
                (SELECT count(*) FROM customer_files WHERE status = 'Submitted' AND tier IS NOT NULL),
                (SELECT count(*) FROM screening_runs),
                (SELECT count(*) FROM risk_assessments),
                (SELECT count(*) FROM audit_entries WHERE action = 'CustomerFileSubmitted'))
            """));

    /// <summary>With the columns and the hash of the older release.</summary>
    private async Task AppendFormat1Async(Guid fileId)
    {
        var last = (await StoredEntriesAsync()).LastOrDefault();
        var entry = AuditEntry.Append(
            last is null ? null : new AuditLink(last.Sequence, last.Hash),
            new AuditFact(
                new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero), new Actor(new Guid(Analyst), [Role.Analyst]),
                AuditAction.CustomerFileCreated, "CustomerFile", fileId, null, "Draft"));
        typeof(AuditEntry).GetProperty(nameof(AuditEntry.Format))!.SetValue(entry, 1);
        await Database.ExecuteAsync(_database, $"""
            INSERT INTO audit_entries (sequence, time, actor_id, actor_roles, action, entity_type, entity_id, state_after, previous_hash, hash)
            VALUES ({entry.Sequence}, '2026-12-23T10:00:00Z', '{Analyst}', 'Analyst', 'CustomerFileCreated', 'CustomerFile',
                '{fileId}', 'Draft', '\x{Convert.ToHexString(entry.PreviousHash)}', '\x{Convert.ToHexString(entry.ComputeHash())}')
            """);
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
