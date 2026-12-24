using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using VeriTier.Adapters.Persistence;
using VeriTier.Application.Audit;
using VeriTier.Application.Retention;

namespace VeriTier.Api.IntegrationTests;

/// <summary>The erasure of customer data through the api, and the gate of Phase 4 (ADR-0022). Every test has its own database.</summary>
public sealed class ErasureTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Retention = "/api/v1/retention";
    private const string Number = "QK731946KX";

    private RetentionWorld _world = null!;

    public async ValueTask InitializeAsync()
    {
        _world = new RetentionWorld(await postgres.CreateDatabaseAsync());
        await _world.PublishAsync("first");
    }

    public ValueTask DisposeAsync() => _world.DisposeAsync();

    /// <summary>
    /// The gate. Alone, the customer is the only one in the database, so that most tables become empty. The places to search come from
    /// the catalog, so a table that is added later is searched too.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Gate_CustomerWithEveryKindOfRow_LeavesNothingThatLeadsToThem(bool isAlone)
    {
        if (!isAlone)
        {
            await _world.InStateAsync("Approved");
        }

        var file = await _world.ApprovedWithHitAsync(Number);
        await _world.PublishAsync("second");
        await RetentionWorld.PostAsync(_world.Analyst, "/api/v1/reviews/screening", new { listNumber = 2 });
        await _world.StartReviewAsync(file, 3, "NewScreeningList");
        await _world.SubmitAsync(file, 4);
        await _world.FinishCaseAsync(file);
        await _world.DecideAsync(file, 5, "Approve", statement: true);
        await _world.StartReviewAsync(file, 6, "RequestedEarly");
        await RetentionWorld.CloseAsync(_world.Analyst, file, 7);
        await Database.ExecuteAsync(_world.Database, "ANALYZE");
        foreach (var kind in _kinds)
        {
            Assert.True(await CountAsync(kind, file) > 0, kind);
        }

        var ids = await IdsAsync(file);
        var secrets = await SecretsAsync(file);
        Assert.Equal(7, secrets.Count);
        // The control of the search: it finds them now, in the tables and in the statistics.
        var before = await SearchAsync(secrets.Concat(ids.Removed));
        Assert.Contains(before, place => place.StartsWith("customer_files.given_name", StringComparison.Ordinal));
        Assert.Contains(before, place => place.StartsWith("screening_run_hits.reference", StringComparison.Ordinal));
        Assert.Contains("pg_stats of screening_run_hits.reference", before);
        Assert.Contains("pg_stats of risk_assessments.id", before);
        var head = await HeadAsync();
        await _world.CleanAsync();

        _world.Clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal("erased 1, refused 0, next -, left 0, pending False", Text(await EraseAsync()));

        // The published list and its statistics are not about a customer.
        var after = await SearchAsync(secrets.Concat(ids.Removed));
        Assert.Equal([], after.Where(place => !place.Contains("screening_entries", StringComparison.Ordinal)));
        foreach (var kind in _kinds)
        {
            Assert.Equal(0, await CountAsync(kind, file));
        }

        Assert.Equal(["file_erasures.case_ids"], (await SearchAsync(ids.Cases)).Where(place => !place.Contains("audit_entries.entity_id", StringComparison.Ordinal)).Distinct());
        Assert.Equal("ClosedPeriodOver:1:2:2:2:1:2", await Database.ScalarAsync<string>(_world.Database, """
            SELECT concat_ws(':', basis, policy_version, assessments, decisions, reviews, comparisons, cardinality(case_ids)) FROM file_erasures
            """));

        var report = await AuditCheck.ReportAsync(_world.Factory.Services, new KeptHeadInput { Sequence = head.Sequence, Hash = head.Hash });
        Assert.Equal((0, 0), (report.FailureCount, report.Groups.Sum(group => group.NotChecked)));
        Assert.Contains("Head", report.Groups.Select(group => group.Group));
        Assert.Equal(1, report.Counts.Erasures);

        // What the page of the file shows.
        var details = await _world.FileAsync(file);
        Assert.Equal(("Erased", "ClosedPeriodOver"), ((string?)details["status"], (string?)details["erasure"]!["basis"]));
        Assert.Null(details["closing"]);
        var history = (await _world.GetAsync($"{RetentionWorld.Files}/{file}/timeline"))["items"]!.AsArray();
        // Created, 2 submissions, 2 cases with 3 entries, 2 decisions, a comparison, 2 reviews, closed and erased.
        Assert.Equal(16, history.Count);
        Assert.Equal("CustomerFileErased", (string?)history[^1]!["action"]);
        foreach (var id in ids.Cases)
        {
            Assert.Equal("case_not_found", (string?)(await AuditScene.SendAsync(_world.Guest, HttpMethod.Get, $"{AuditScene.Cases}/{id}", null, 404))["code"]);
        }
    }

    [Theory]
    [InlineData("Rejected", 7, "RejectedPeriodOver")]
    [InlineData("Draft", 30, "DraftPeriodOver")]
    public async Task EraseDue_RejectedFileAndOldDraft_AreEmptiedOnTheirDayAndNotBefore(string status, int days, string basis)
    {
        var (file, _) = await _world.InStateAsync(status);
        var secrets = await SecretsAsync(file);
        // The clock stands at 22:30, so the day begins 90 minutes later.
        _world.Clock.Advance(TimeSpan.FromDays(days - 1) + TimeSpan.FromMinutes(89));
        Assert.Equal("erased 0, refused 0, next -, left 0, pending False", Text(await EraseAsync()));
        Assert.Equal(DateOnly.FromDateTime(_world.Clock.GetUtcNow().UtcDateTime).AddDays(1), Day((await _world.FileAsync(file))["erasableOn"]));

        _world.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal("erased 1, refused 0, next -, left 0, pending False", Text(await EraseAsync()));

        Assert.Equal([], (await SearchAsync(secrets)).Where(place => !place.Contains("screening_entries", StringComparison.Ordinal)));
        Assert.Equal(basis, await Database.ScalarAsync<string>(_world.Database, "SELECT basis FROM file_erasures"));
        await _world.CleanAsync();
    }

    [Fact]
    public async Task EraseOnRequest_Draft_IsEmptiedAtOnceAndTheDocumentIsFreeAgain()
    {
        var file = await _world.CreateAsync("Quiladran", "Wexustra", Number);
        var secrets = await SecretsAsync(file);
        var body = SyntheticFile.Body(Number);
        Assert.Equal("duplicate_document", Code(await RetentionWorld.PostAsync(_world.Preparer, RetentionWorld.Files, body, 409)));
        Assert.Equal("stale_version", Code(await RequestAsync(file, 2, 409)));

        var answer = await RequestAsync(file, 1, 200);

        Assert.Equal(("Erased", "DraftOnRequest"), ((string?)answer["status"], (string?)answer["erasure"]!["basis"]));
        Assert.True(JsonNode.DeepEquals(answer, await _world.FileAsync(file)));
        Assert.Equal([], (await SearchAsync(secrets)).Where(place => !place.Contains("screening_entries", StringComparison.Ordinal)));
        await _world.CleanAsync();
        await RetentionWorld.PostAsync(_world.Preparer, RetentionWorld.Files, body, 201);
        Assert.Equal("not_erasable", Code(await RequestAsync(file, 2, 409)));
    }

    [Theory]
    [InlineData("Submitted")]
    [InlineData("InformationRequested")]
    [InlineData("Approved")]
    [InlineData("InReview")]
    [InlineData("Rejected")]
    [InlineData("Closed")]
    public async Task EraseOnRequest_AnotherState_IsRefusedAndOnlyFinalOnesAreEverDue(string status)
    {
        var (file, version) = await _world.InStateAsync(status);
        Assert.Equal("not_erasable", Code(await RequestAsync(file, version, 409)));

        _world.Clock.Advance(TimeSpan.FromDays(4000));

        Assert.Equal("not_erasable", Code(await RequestAsync(file, version, 409)));
        Assert.Equal(status is "Rejected" or "Closed" ? 1 : 0, (int)(await StatusAsync())["due"]!);
    }

    /// <summary>One changed row each. A comparison after the approval, so every kind of row is there.</summary>
    [Theory]
    [InlineData("UPDATE risk_assessments SET points = points + 1")]
    [InlineData("UPDATE screening_run_hits SET token_alignment = 0.9")]
    [InlineData("DELETE FROM review_case_findings")]
    [InlineData("UPDATE customer_file_decisions SET decided_by = gen_random_uuid()")]
    [InlineData("DELETE FROM customer_file_decisions")]
    [InlineData("UPDATE file_closures SET reason = 'EndedByUs'")]
    [InlineData("UPDATE customer_files SET updated_at = updated_at - interval '1 day' WHERE status = 'Closed'")]
    [InlineData("DELETE FROM customer_file_preparers")]
    [InlineData("UPDATE audit_entries SET actor_roles = 'Admin' WHERE action = 'CustomerFileApproved'")]
    [InlineData("UPDATE customer_files SET occupation = 'Quiladran' WHERE status = 'Closed'")]
    public async Task EraseDue_FileThatDoesNotFitTheTrail_IsRefusedWholeAndTheOthersGoOn(string change)
    {
        var changed = await _world.ApprovedWithHitAsync();
        await RetentionWorld.CloseAsync(_world.Analyst, changed, 3);
        var drafts = new[] { await _world.CreateAsync(), await _world.CreateAsync() };
        _world.Clock.Advance(TimeSpan.FromDays(31));
        await Database.ExecuteAsync(_world.Database, "SET session_replication_role = replica; " + change.Replace(
            "DELETE FROM customer_file_preparers", $"DELETE FROM customer_file_preparers WHERE customer_file_id = '{changed}'", StringComparison.Ordinal));
        var rows = await RowsAsync(changed);

        var answer = await EraseAsync();

        Assert.Equal("erased 2, refused 1, next -, left 1, pending False", Text(answer));
        Assert.Equal(changed, (Guid)answer["refused"]![0]!);
        Assert.Equal(rows, await RowsAsync(changed));
        foreach (var draft in drafts)
        {
            Assert.Equal("Erased", (string?)(await _world.FileAsync(draft))["status"]);
        }

        // It stays due, and the run ends all the same.
        Assert.Equal("erased 0, refused 1, next -, left 1, pending False", Text(await EraseAsync()));
    }

    /// <summary>The first page has only refused files. The cursor goes on, and the last answer has none.</summary>
    [Fact]
    public async Task EraseDue_MoreThanOneRequest_GoesThroughAllOnceAndEnds()
    {
        const int size = EraseCustomerFiles.FilesPerRequest;
        for (var index = 0; index < size + 3; index++)
        {
            await _world.CreateAsync();
        }

        await Database.ExecuteAsync(_world.Database, $"""
            DELETE FROM customer_file_preparers WHERE customer_file_id IN (SELECT id FROM customer_files ORDER BY updated_at, id LIMIT {size})
            """);
        _world.Clock.Advance(TimeSpan.FromDays(31));
        var status = await StatusAsync();
        Assert.Equal((size + 3, GetRetention.FirstFiles), ((int)status["due"]!, status["files"]!.AsArray().Count));

        var first = await EraseAsync();
        Assert.Equal((0, size, size + 3), ((int)first["erased"]!, first["refused"]!.AsArray().Count, (int)first["left"]!));
        var second = await EraseAsync(after: (string?)first["next"]);

        Assert.Equal($"erased 3, refused 0, next -, left {size}, pending False", Text(second));
        foreach (var after in new[] { "", "2027-01-01", $"{Guid.NewGuid()}", $"2027-01-01T00:00:00.000000Z_{Guid.NewGuid()} " })
        {
            var refused = await RetentionWorld.PostAsync(_world.Admin, Retention + "/erasures", new { after }, 400);
            Assert.Equal("after", (string?)refused["errors"]![0]!["field"]);
        }
    }

    /// <summary>The second one read the draft before the first one saved it.</summary>
    [Theory]
    [InlineData("erasure", "edit")]
    [InlineData("edit", "erasure")]
    [InlineData("erasure", "submission")]
    [InlineData("submission", "erasure")]
    [InlineData("erasure", "erasure")]
    public async Task Race_ErasureOfADraftAndAnotherCommand_OnlyTheFirstIsSaved(string first, string second)
    {
        var file = await _world.CreateAsync();
        _world.Clock.Advance(TimeSpan.FromMilliseconds(1));

        var (_, refused) = await Database.InOrderAsync(
            _world.Database, UnitOfWork.AdvisoryLockKey, () => Command(first, _world.Admin, 200), () => Command(second, _world.SecondAdmin, 409));

        Assert.Equal("stale_version", Code(refused));
        Assert.Equal(2, (int)(await _world.FileAsync(file))["version"]!);
        Assert.Equal(first == "erasure" ? 1 : 0, await Database.ScalarAsync<long>(_world.Database, "SELECT count(*) FROM file_erasures"));
        await _world.CleanAsync();

        Task<JsonObject> Command(string name, HttpClient admin, int expected) => name switch
        {
            "erasure" => RetentionWorld.PostAsync(admin, $"{RetentionWorld.Files}/{file}/erasure", new { version = 1 }, expected),
            "edit" => AuditScene.SendAsync(_world.Preparer, HttpMethod.Put, $"{RetentionWorld.Files}/{file}", SyntheticFile.Body(null, 1, "Other"), expected),
            _ => RetentionWorld.PostAsync(_world.Preparer, $"{RetentionWorld.Files}/{file}/submission", new { version = 1 }, expected),
        };
    }

    [Fact]
    public async Task Race_TwoAdminsRunIt_EachFileIsErasedOnce()
    {
        await _world.InStateAsync("Closed");
        _world.Clock.Advance(TimeSpan.FromDays(8));

        var (first, second) = await Database.InOrderAsync(
            _world.Database, UnitOfWork.AdvisoryLockKey, () => EraseAsync(_world.Admin), () => EraseAsync(_world.SecondAdmin));

        // The second one is no error and no refusal: the file is not due any more.
        Assert.Equal((1, 0), ((int)first["erased"]!, (int)second["erased"]!));
        Assert.Equal((0, 0), (second["refused"]!.AsArray().Count, (int)second["left"]!));
        await _world.CleanAsync();
    }

    /// <summary>An erasure waits while a file is closed. A closing never gets a file that is due, so it always loses its state before.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Race_ErasureOfADueDraftAndAnEdit_TheRunGoesOn(bool isEditFirst)
    {
        var edited = await _world.CreateAsync();
        var other = await _world.CreateAsync();
        _world.Clock.Advance(TimeSpan.FromDays(31));
        Func<Task<JsonObject>> run = () => EraseAsync();
        Func<Task<JsonObject>> edit = () => AuditScene.SendAsync(
            _world.Preparer, HttpMethod.Put, $"{RetentionWorld.Files}/{edited}", SyntheticFile.Body(null, 1, "Other"), isEditFirst ? 200 : 409);

        var (first, second) = await Database.InOrderAsync(
            _world.Database, UnitOfWork.AdvisoryLockKey, isEditFirst ? edit : run, isEditFirst ? run : edit);

        Assert.Equal(isEditFirst ? 1 : 2, (int)(isEditFirst ? second : first)["erased"]!);
        Assert.Equal(isEditFirst ? "Draft" : "Erased", (string?)(await _world.FileAsync(edited))["status"]);
        Assert.Equal("Erased", (string?)(await _world.FileAsync(other))["status"]);
        await _world.CleanAsync();
    }

    [Theory]
    [InlineData(null, 401, 401)]
    [InlineData("", 403, 403)]
    [InlineData("Analyst", 403, 403)]
    [InlineData("Reviewer", 403, 403)]
    [InlineData("Admin", 200, 200)]
    public async Task Endpoints_EachRole_ReadOrEraseAsAllowed(string? roles, int read, int erase)
    {
        await _world.InStateAsync("Closed");
        var draft = await _world.CreateAsync();
        _world.Clock.Advance(TimeSpan.FromDays(8));
        using var client = roles is null ? _world.Factory.CreateClient() : _world.Client(9, roles.Split(',', StringSplitOptions.RemoveEmptyEntries));

        string[] answers =
        [
            (await AuditScene.SendAsync(client, HttpMethod.Get, Retention, null, read)).ToJsonString(),
            (await RetentionWorld.PostAsync(client, Retention + "/erasures", new { }, erase)).ToJsonString(),
            (await RetentionWorld.PostAsync(client, $"{RetentionWorld.Files}/{draft}/erasure", new { version = 1 }, erase)).ToJsonString(),
        ];

        Assert.All(answers, answer => Assert.DoesNotContain("00000000-0000-4000-8000", answer, StringComparison.Ordinal));
        Assert.All(answers, answer => Assert.DoesNotContain("Zyxwina", answer, StringComparison.Ordinal));
        Assert.Equal(erase == 200 ? 2 : 0, await Database.ScalarAsync<long>(_world.Database, "SELECT count(*) FROM file_erasures"));
    }

    [Fact]
    public async Task Status_FilesOfEachKind_ShowsThePolicyAndWhatIsDue()
    {
        await _world.InStateAsync("Rejected");
        var closed = await _world.InStateAsync("Closed");
        await _world.CreateAsync();
        _world.Clock.Advance(TimeSpan.FromDays(8));

        var status = await StatusAsync();

        Assert.Equal(
            "1: RejectedPeriodOver Rejected 7 1,ClosedPeriodOver Closed 7 1,DraftPeriodOver Draft 30 0",
            $"{status["policyVersion"]}: " + string.Join(',', status["periods"]!.AsArray().Select(item => $"{item!["basis"]} {item["status"]} {item["days"]} {item["due"]}")));
        Assert.Equal((2, false), ((int)status["due"]!, (bool)status["isCleanupPending"]!));
        Assert.Equal(closed.Id, (Guid)status["files"]![1]!["id"]!);
        Assert.Equal(Day((await _world.FileAsync(closed.Id))["erasableOn"]), Day(status["files"]![1]!["dueOn"]));
    }

    /// <summary>The erasure is saved, the log has no value, "Retention" shows it, and the next run repeats it although nothing is due.</summary>
    [Fact]
    public async Task Cleanup_ThatCannotFinish_LeavesATraceAndIsRepeated()
    {
        var file = await _world.CreateAsync("Quiladran", "Wexustra", Number);
        // A table with one row has no statistics of its values. This one is not due.
        await _world.InStateAsync("Approved");
        await Database.ExecuteAsync(_world.Database, "ANALYZE");
        var secrets = await SecretsAsync(file);
        _world.Clock.Advance(TimeSpan.FromDays(31));
        var role = $"app_{Guid.NewGuid():N}";
        // Everything that the api needs but the ownership: PostgreSQL only warns about the VACUUM then.
        await Database.ExecuteAsync(_world.Database, $"""
            CREATE ROLE {role} LOGIN PASSWORD 'synthetic'; GRANT ALL ON ALL TABLES IN SCHEMA public TO {role};
            GRANT ALL ON SCHEMA public TO {role};
            REVOKE MAINTAIN ON ALL TABLES IN SCHEMA public FROM {role}
            """);
        var limited = new NpgsqlConnectionStringBuilder(_world.Database) { Username = role, Password = "synthetic" }.ConnectionString;
        await using (var world = new RetentionWorld(limited))
        {
            world.Clock.SetUtcNow(_world.Clock.GetUtcNow());
            Assert.Equal("erased 1, refused 0, next -, left 0, pending True", Text(await RetentionWorld.PostAsync(world.Admin, Retention + "/erasures", new { })));
        }

        Assert.Contains(await SearchAsync(secrets), place => place.StartsWith("pg_stats", StringComparison.Ordinal));
        Assert.Equal((0, true), ((int)(await StatusAsync())["due"]!, (bool)(await StatusAsync())["isCleanupPending"]!));

        Assert.Equal("erased 0, refused 0, next -, left 0, pending False", Text(await EraseAsync()));

        Assert.Equal([], (await SearchAsync(secrets)).Where(place => !place.Contains("screening_entries", StringComparison.Ordinal)));
        Assert.False((bool)(await StatusAsync())["isCleanupPending"]!);
    }

    [Fact]
    public async Task Check_ErasureChangedInTheDatabase_FindsEachChange()
    {
        var file = await _world.ApprovedWithHitAsync();
        await RetentionWorld.CloseAsync(_world.Analyst, file, 3);
        _world.Clock.Advance(TimeSpan.FromDays(8));
        await Database.ExecuteAsync(_world.Database, """
            CREATE TABLE kept_run AS SELECT * FROM screening_runs; CREATE TABLE kept_file AS SELECT * FROM customer_files;
            CREATE TABLE kept_closing AS SELECT * FROM file_closures
            """);
        await EraseAsync();
        await Database.ExecuteAsync(_world.Database, "CREATE TABLE kept_empty AS SELECT * FROM customer_files; CREATE TABLE kept_record AS SELECT * FROM file_erasures");
        await _world.CleanAsync();

        await FindsAsync("erased_rows_left", "INSERT INTO screening_runs SELECT * FROM kept_run", "DELETE FROM screening_runs");
        await FindsAsync("erased_rows_left", "INSERT INTO file_closures SELECT * FROM kept_closing", "DELETE FROM file_closures");
        await FindsAsync(
            "erased_values_left,file_state_differs,update_time_differs",
            "DELETE FROM customer_files; INSERT INTO customer_files SELECT * FROM kept_file", "DELETE FROM customer_files; INSERT INTO customer_files SELECT * FROM kept_empty");
        const string back = "UPDATE file_erasures e SET (basis, decisions, erased_by, case_ids) = (SELECT basis, decisions, erased_by, case_ids FROM kept_record)";
        await FindsAsync("erasure_changed,erasure_unmatched,four_eyes_unproven", "UPDATE file_erasures SET basis = 'RejectedPeriodOver'", back);
        await FindsAsync("erasure_changed,erasure_unmatched,four_eyes_unproven", "UPDATE file_erasures SET erased_by = gen_random_uuid()", back);
        await FindsAsync("erasure_changed,erasure_counts_differ,erasure_unmatched,four_eyes_unproven", "UPDATE file_erasures SET decisions = 2", back);
        await FindsAsync("case_end_unmatched,case_deleted,erasure_changed,erasure_unmatched,four_eyes_unproven", "UPDATE file_erasures SET case_ids = '{}'", back);
        await FindsAsync(
            "case_end_unmatched,case_deleted,erasure_unmatched,four_eyes_unproven", "DELETE FROM file_erasures", "INSERT INTO file_erasures SELECT * FROM kept_record");
        await FindsAsync("unreadable_value", "UPDATE file_erasures SET basis = 'Quiladran'", back);

        // Emptied by hand, without a record.
        var (other, _) = await _world.InStateAsync("Draft");
        await Database.ExecuteAsync(_world.Database, $"""
            UPDATE customer_files f SET (status, {Data}) = (SELECT 'Erased', {Data} FROM kept_empty) WHERE id = '{other}'
            """);
        Assert.Equal("erasure_missing,file_state_differs", await _world.CodesAsync());

        async Task FindsAsync(string codes, string change, string undo)
        {
            await Database.ExecuteAsync(_world.Database, "SET session_replication_role = replica; " + change);
            Assert.Equal(codes, await _world.CodesAsync());
            await Database.ExecuteAsync(_world.Database, "SET session_replication_role = replica; " + undo);
            await _world.CleanAsync();
        }
    }

    /// <summary>With the id of the assessment and the kept ids, somebody could try what a hash covers. Every GET that the api has is read.</summary>
    [Fact]
    public async Task Api_EveryAnswer_NeverHasTheIdOfARowThatAnErasureRemoves()
    {
        var file = await _world.ApprovedWithHitAsync();
        await _world.PublishAsync("second");
        await RetentionWorld.PostAsync(_world.Analyst, "/api/v1/reviews/screening", new { listNumber = 2 });
        var closed = await _world.InStateAsync("Closed");
        var rejected = await _world.InStateAsync("Rejected");
        for (var index = 0; index < 51; index++)
        {
            await _world.InStateAsync(index % 17 == 0 ? "InReview" : "Submitted");
            await _world.InStateAsync("Approved");
        }

        var ids = await IdsAsync();
        Assert.True(ids.Removed.Count > 200);
        using var client = _world.Client(9, "Analyst", "Reviewer", "Admin");
        var read = 0;
        var pages = new Queue<string>(_world.Factory.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IHttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
            .Select(endpoint => endpoint.RoutePattern.RawText!).Where(path => path.StartsWith("/api/", StringComparison.Ordinal))
            .SelectMany(Paths));
        while (pages.TryDequeue(out var path))
        {
            using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(response.IsSuccessStatusCode || path.Contains($"{rejected.Id}", StringComparison.Ordinal) || path.Contains($"{closed.Id}", StringComparison.Ordinal), $"{path} {text}");
            Assert.DoesNotContain(ids.Removed, id => text.Contains(id, StringComparison.OrdinalIgnoreCase));
            read++;
            if (response.IsSuccessStatusCode && JsonNode.Parse(text) is JsonObject body && body["next"] is { } next)
            {
                // The address of the next page.
                var first = path.Split("after=")[0].TrimEnd('?', '&');
                pages.Enqueue($"{first}{(first.Contains('?', StringComparison.Ordinal) ? '&' : '?')}after={Uri.EscapeDataString(next.ToString())}");
            }
        }

        Assert.True(read > 30, $"{read} answers");

        IEnumerable<string> Paths(string route) => route switch
        {
            _ when route.Contains("/cases/{id", StringComparison.Ordinal) => ids.Cases.Take(1).Select(id => Fill(route, id)),
            _ when route.Contains("/customer-files/{id", StringComparison.Ordinal) =>
                new[] { file, closed.Id, rejected.Id }.Select(id => Fill(route, $"{id}")),
            _ when route.Contains("/screening-lists/{id", StringComparison.Ordinal) => [Fill(route, ids.List)],
            _ when route.EndsWith("/decisions", StringComparison.Ordinal) =>
                _decisionStates.Select(state => $"{route}?state={state}"),
            _ => [route],
        };
        static string Fill(string route, string id) => System.Text.RegularExpressions.Regex.Replace(route, @"\{[^}]+\}", id);
    }

    private static readonly string[] _decisionStates = ["Waiting", "Approved", "Rejected"];

    private const string Data =
        "tier, points, next_review_on, given_name, family_name, date_of_birth, nationality, country_of_residence, document_type, "
        + "document_issuing_country, document_fingerprint, document_last4, occupation, expected_monthly_volume_usd, source_of_funds, is_politically_exposed";

    /// <summary>With the column of their file.</summary>
    private static readonly string[] _kinds =
    [
        "screening_runs", "screening_run_hits", "risk_assessments", "risk_contributions", "review_cases", "review_case_findings",
        "customer_file_decisions", "file_reviews", "file_comparisons", "file_comparison_hits", "file_closures",
    ];

    private Task<long> CountAsync(string table, Guid file) => Database.ScalarAsync<long>(_world.Database, table switch
    {
        "screening_run_hits" => $"SELECT count(*) FROM {table} JOIN screening_runs r ON r.id = screening_run_id WHERE r.customer_file_id = '{file}'",
        "risk_contributions" => $"SELECT count(*) FROM {table} JOIN risk_assessments r ON r.id = risk_assessment_id WHERE r.customer_file_id = '{file}'",
        "review_case_findings" => $"SELECT count(*) FROM {table} JOIN review_cases r ON r.id = review_case_id WHERE r.customer_file_id = '{file}'",
        "file_comparison_hits" => $"SELECT count(*) FROM {table} JOIN file_comparisons r ON r.id = file_comparison_id WHERE r.customer_file_id = '{file}'",
        _ => $"SELECT count(*) FROM {table} WHERE customer_file_id = '{file}'",
    });

    /// <summary>Every value of the customer that no other row could have by chance, and the references of their hits.</summary>
    private async Task<IReadOnlyList<string>> SecretsAsync(Guid file)
    {
        // Codes such as "PE" or "Passport" are also in closed lists and names of columns. They are in the same rows, whose columns are null.
        var values = await Database.ScalarAsync<string[]>(_world.Database, $"""
            SELECT ARRAY[given_name, family_name, date_of_birth::text, document_last4, encode(document_fingerprint, 'hex')]
                || ARRAY(SELECT DISTINCT h.reference::text FROM screening_run_hits h JOIN screening_runs r ON r.id = h.screening_run_id WHERE r.customer_file_id = f.id)
            FROM customer_files f WHERE id = '{file}'
            """);
        SearchedValue.AssertNotByChance(values);
        return values;
    }

    private sealed record RowIds(IReadOnlyList<string> Removed, IReadOnlyList<string> Cases, string List);

    private static readonly string[] _withIds =
        ["screening_runs", "risk_assessments", "customer_file_decisions", "file_reviews", "file_comparisons", "file_closures"];

    /// <param name="file">Null for the rows of all files.</param>
    private async Task<RowIds> IdsAsync(Guid? file = null) => new(
        await Database.ScalarAsync<string[]>(_world.Database, "SELECT array_agg(id::text) FROM ("
            + string.Join(" UNION ", _withIds.Select(table => $"SELECT id FROM {table} {(file is null ? "" : $"WHERE customer_file_id = '{file}'")}")) + ") AS ids"),
        await Database.ScalarAsync<string[]>(_world.Database, "SELECT COALESCE(array_agg(id::text), '{}') FROM review_cases"
            + (file is null ? "" : $" WHERE customer_file_id = '{file}'")),
        await Database.ScalarAsync<string>(_world.Database, "SELECT id::text FROM screening_lists LIMIT 1"));

    /// <summary>
    /// The places that have one of the texts: every column of every table of the database, whatever its schema, and what the planner keeps.
    /// </summary>
    private async Task<List<string>> SearchAsync(IEnumerable<string> texts)
    {
        await using var connection = await Database.OpenAsync(_world.Database);
        var columns = new List<(string Name, string Sql)>();
        await using (var catalog = new NpgsqlCommand("""
            SELECT c.relname || '.' || a.attname, format('SELECT %I::text AS value FROM %I.%I', a.attname, n.nspname, c.relname)
            FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p', 'm') AND a.attnum > 0 AND NOT a.attisdropped
                AND n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg_toast%'
            """, connection))
        await using (var reader = await catalog.ExecuteReaderAsync(TestContext.Current.CancellationToken))
        {
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                columns.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        Assert.True(columns.Count > 100, "The catalog has every column.");
        // Also of indexes: pg_stats has their expressions.
        columns.Add(("pg_stats", """
            SELECT concat_ws(' ', most_common_vals::text, histogram_bounds::text, most_common_elems::text) || ' in ' || tablename || '.' || attname AS value
            FROM pg_stats WHERE schemaname NOT IN ('pg_catalog', 'information_schema')
            """));
        var found = new List<string>();
        foreach (var (name, sql) in columns)
        {
            await using var search = new NpgsqlCommand(
                $"SELECT value, wanted FROM ({sql}) AS rows JOIN unnest($1::text[]) AS wanted ON position(lower(wanted) IN lower(value)) > 0", connection);
            search.Parameters.Add(new NpgsqlParameter<string[]> { TypedValue = [.. texts] });
            await using var reader = await search.ExecuteReaderAsync(TestContext.Current.CancellationToken);
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                found.Add(name == "pg_stats" ? $"pg_stats of{reader.GetString(0).Split(" in ")[^1].Insert(0, " ")}" : name);
            }
        }

        return found;
    }

    private Task<string> RowsAsync(Guid file) => Database.ScalarAsync<string>(_world.Database, $"""
        SELECT concat_ws(':', (SELECT f::text FROM customer_files f WHERE id = '{file}'),
            {string.Join(", ", _kinds.Select(kind => $"(SELECT count(*) FROM {kind})"))}, (SELECT count(*) FROM audit_entries WHERE entity_id = '{file}'))
        """);

    private Task<JsonObject> EraseAsync(HttpClient? client = null, string? after = null) =>
        RetentionWorld.PostAsync(client ?? _world.Admin, Retention + "/erasures", new { after });

    private Task<JsonObject> RequestAsync(Guid file, int version, int expected) =>
        RetentionWorld.PostAsync(_world.Admin, $"{RetentionWorld.Files}/{file}/erasure", new { version }, expected);

    private Task<JsonObject> StatusAsync() => AuditScene.SendAsync(_world.Admin, HttpMethod.Get, Retention, null, 200);

    private async Task<AuditHeadItem> HeadAsync() => (await AuditCheck.ReportAsync(_world.Factory.Services)).Head!;

    private static string Text(JsonObject answer) =>
        $"erased {answer["erased"]}, refused {answer["refused"]!.AsArray().Count}, next {(answer["next"] is null ? "-" : "yes")}, left {answer["left"]}, "
        + $"pending {(bool)answer["isCleanupPending"]!}";

    private static DateOnly Day(JsonNode? value) => DateOnly.Parse((string)value!, null);

    private static string? Code(JsonObject answer) => (string?)answer["code"];
}
