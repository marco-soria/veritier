using System.Net;
using System.Text.Json.Nodes;
using Npgsql;
using VeriTier.Application.Audit;

namespace VeriTier.Api.IntegrationTests;

/// <summary>The history of a file, the whole trail and the check of it (ADR-0018).</summary>
public sealed class AuditTests(AuditScene scene) : IClassFixture<AuditScene>
{
    private const string Entries = "/api/v1/audit/entries";
    private const string Check = "/api/v1/audit/check";
    private static readonly string[] _users = [AuditScene.Preparer, AuditScene.Worker, AuditScene.Reviewer, AuditScene.Admin, AuditScene.Guest];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Check_IntactDatabase_CountsWhatItReadAndHasNoFailure()
    {
        var database = await scene.CopyAsync();

        var report = await AuditScene.CheckAsync(database);

        Assert.Equal((0, new AuditCounts(15, 2, 3, 2, 2, 0, 0, 0, 0)), (report.FailureCount, report.Counts));
        Assert.Equal(
            "StoredValues Chain Assessments Cases Decisions Reviews Comparisons Closures Erasures FileStates Preparers FourEyes", string.Join(' ', report.Groups.Select(group => group.Group)));
        Assert.Equal(
            (15, await Database.ScalarAsync<string>(database, "SELECT encode(hash, 'hex') FROM audit_entries WHERE sequence = 15")),
            (report.Head!.Sequence, report.Head.Hash));
    }

    /// <summary>One change each. A code has the sequence of its entry, and then come the groups with rows that they could not check.</summary>
    [Theory]
    // The chain.
    [InlineData("UPDATE audit_entries SET time = time + interval '1 second' WHERE sequence = 1", "entry_changed:1")]
    [InlineData("UPDATE audit_entries SET actor_roles = 'Admin' WHERE sequence = 8", "entry_changed:8")]
    [InlineData("UPDATE audit_entries SET sequence = 99 WHERE sequence = 2; UPDATE audit_entries SET sequence = 2 WHERE sequence = 14; UPDATE audit_entries SET sequence = 14 WHERE sequence = 99", "chain_broken:2,entry_changed:2,chain_broken:3,chain_broken:14,entry_changed:14,chain_broken:15,file_state_differs,update_time_differs")]
    [InlineData("DELETE FROM audit_entries WHERE sequence = 8", "chain_broken:9")]
    [InlineData("DELETE FROM audit_entries WHERE sequence = 15", "assessment_changed,file_state_differs,update_time_differs,submission_differs")]
    [InlineData("UPDATE audit_entries SET evidence_hash = previous_hash WHERE sequence = 8", "entry_changed:8,unexpected_evidence:8")]
    // The assessments.
    [InlineData("UPDATE risk_assessments SET points = points + 1 WHERE customer_file_id = {waiting}", "assessment_changed,submission_unmatched:15,tier_copy_differs")]
    [InlineData("UPDATE screening_run_hits SET token_alignment = 0.9", "assessment_changed,assessment_changed,submission_unmatched:3,submission_unmatched:9,four_eyes_unproven,four_eyes_unproven")]
    [InlineData("UPDATE customer_files SET tier = 'Enhanced' WHERE id = {waiting}", "tier_copy_differs")]
    [InlineData("UPDATE customer_files SET points = points + 1 WHERE id = {twice}", "tier_copy_differs")]
    [InlineData("DELETE FROM screening_runs WHERE customer_file_id = {waiting}", "run_missing | Assessments 2,Cases 1")]
    [InlineData("DELETE FROM risk_assessments WHERE customer_file_id = {waiting}", "assessment_missing:15 | Assessments 1,FileStates 1")]
    [InlineData("DELETE FROM risk_assessments WHERE id = (SELECT risk_assessment_id FROM review_cases WHERE id = {case2})", "assessment_missing:9 | Assessments 1,Cases 1,Decisions 1,FileStates 1,FourEyes 3")]
    [InlineData("DELETE FROM screening_lists", "list_missing")]
    // The cases.
    [InlineData("UPDATE review_case_findings SET finding = 'ConfirmedMatch' WHERE review_case_id = {case1}", "case_changed,case_end_unmatched:6,four_eyes_unproven")]
    [InlineData("UPDATE review_cases SET customer_file_id = {waiting} WHERE id = {case2}", "case_moved,case_changed,case_end_unmatched:12,four_eyes_unproven")]
    [InlineData("UPDATE review_cases SET status = 'Open' WHERE id = {case1}", "case_state_differs")]
    [InlineData("DELETE FROM review_cases WHERE id = {case1}", "case_missing,case_end_unmatched:6,case_deleted,four_eyes_unproven")]
    // The decisions.
    [InlineData("UPDATE customer_file_decisions SET reason = 'Document' WHERE kind = 'RequestInformation'", "decision_changed,decision_unmatched:7")]
    [InlineData("UPDATE customer_file_decisions SET next_review_on = next_review_on + 1", "decision_changed,decision_unmatched:13,next_review_differs")]
    [InlineData("DELETE FROM customer_file_decisions WHERE kind = 'Approve'", "decision_unmatched:13,file_state_differs,next_review_differs")]
    // The files.
    [InlineData("UPDATE customer_files SET status = 'Rejected' WHERE id = {twice}", "file_state_differs")]
    [InlineData("UPDATE customer_files SET status = 'InReview' WHERE id = {twice}", "file_state_differs")]
    [InlineData("UPDATE customer_files SET next_review_on = next_review_on + 1 WHERE id = {twice}", "next_review_differs")]
    [InlineData("DELETE FROM customer_files WHERE id = {waiting}", "file_missing")]
    // The period until the erasure runs from it.
    [InlineData("UPDATE customer_files SET updated_at = updated_at - interval '8 days' WHERE id = {twice}", "update_time_differs")]
    [InlineData("UPDATE customer_files SET updated_at = updated_at + interval '1 microsecond' WHERE id = {waiting}", "update_time_differs")]
    // The preparers.
    [InlineData("DELETE FROM customer_file_preparers WHERE customer_file_id = {twice}", "preparers_differ")]
    [InlineData("INSERT INTO customer_file_preparers (customer_file_id, user_id) VALUES ({twice}, gen_random_uuid())", "preparers_differ")]
    [InlineData("UPDATE customer_files SET submitted_by = gen_random_uuid() WHERE id = {waiting}", "submission_differs")]
    [InlineData("UPDATE customer_files SET submitted_at = submitted_at + interval '1 day' WHERE id = {waiting}", "submission_differs")]
    // What the check does not prove, as the page says.
    [InlineData("UPDATE customer_files SET given_name = 'Zyxwina', date_of_birth = '1980-01-01', occupation = 'Student'", "")]
    [InlineData("UPDATE customer_files SET version = version + 1, created_at = created_at - interval '1 day'", "")]
    [InlineData("UPDATE screening_entries SET date_of_birth = '1950-01-01'", "")]
    // Values that cannot be read.
    [InlineData("UPDATE customer_files SET status = 'Zyxwina' WHERE id = {waiting}", "unreadable_value | Assessments 1,FileStates 1,Preparers 1")]
    [InlineData("UPDATE customer_files SET occupation = 'Zyxwina', nationality = 'QQ' WHERE id = {waiting}", "unreadable_value")]
    [InlineData("UPDATE customer_files SET submitted_at = 'infinity' WHERE id = {waiting}", "unreadable_value | Assessments 1,FileStates 1,Preparers 1")]
    [InlineData("UPDATE customer_files SET next_review_on = '20000-01-01' WHERE id = {twice}", "unreadable_value | Assessments 1,FileStates 1,Preparers 1")]
    [InlineData("UPDATE risk_assessments SET rules = '{Zyxwina}' WHERE customer_file_id = {waiting}", "unreadable_value | Assessments 3,Cases 1,FileStates 1")]
    [InlineData("UPDATE risk_assessments SET tier = 'Zyxwina' WHERE customer_file_id = {twice}", "unreadable_value,unreadable_value | Assessments 5,Cases 4,Decisions 2,FileStates 1,FourEyes 4")]
    [InlineData("UPDATE risk_contributions SET factor = 'Zyxwina' WHERE position = 0", "unreadable_value,unreadable_value,unreadable_value | Assessments 8,Cases 5,Decisions 2,FileStates 2,FourEyes 4")]
    [InlineData("UPDATE screening_runs SET ran_at = '-infinity' WHERE customer_file_id = {waiting}", "unreadable_value | Assessments 2,Cases 1")]
    [InlineData("UPDATE review_cases SET status = 'Zyxwina' WHERE id = {case2}", "unreadable_value | Cases 3,FourEyes 3")]
    [InlineData("UPDATE review_case_findings SET reason = 'Zyxwina' WHERE review_case_id = {case2}", "unreadable_value | Cases 3,FourEyes 3")]
    [InlineData("UPDATE customer_file_decisions SET kind = 'Zyxwina' WHERE kind = 'Approve'", "unreadable_value | Decisions 2,FileStates 1")]
    [InlineData("UPDATE screening_entries SET kind = 'Zyxwina', nationalities = '{QQ}' WHERE reference = 'PEP-0004'", "unreadable_value")]
    [InlineData("UPDATE audit_entries SET action = 'Zyxwina' WHERE sequence = 15", "unreadable_value:15,entry_changed:15 | Assessments 1,FileStates 1,Preparers 1")]
    [InlineData("UPDATE audit_entries SET time = '20000-01-01' WHERE sequence = 8", "unreadable_value:8 | Chain 1,FileStates 1,Preparers 1,FourEyes 2")]
    public async Task Check_OneChangeInTheDatabase_GivesItsCodes(string change, string expected)
    {
        var database = await scene.CopyAsync();
        await scene.TamperAsync(database, change);

        var report = await AuditScene.CheckAsync(database);

        // Whole: Assert.Equal would cut it.
        Assert.True(expected == Summary(report), $"{change} => {Summary(report)}");
        Assert.All(report.Failures, failure => Assert.True(failure.SubjectId is not null || failure.Sequence is not null));
    }

    /// <summary>After a rollback the older release meets an action that it does not know.</summary>
    [Fact]
    public async Task Check_CorrectEntryOfANewerRelease_KeepsTheChainAndIsReportedAsUnreadable()
    {
        var database = await scene.CopyAsync();
        await AuditScene.AppendAsync(database, "FutureAction", "CustomerFile", scene.Twice, "Approved");
        await AuditScene.AppendAsync(database, "FutureAction", "FutureThing", scene.Waiting, "Future");

        var report = await AuditScene.CheckAsync(database);

        Assert.Equal("unreadable_value:16,unreadable_value:17 | FileStates 2,Preparers 2,FourEyes 2", Summary(report));
        Assert.Equal((0, 0), report.Groups.Where(group => group.Group == "Chain").Select(group => (group.Failures, group.NotChecked)).Single());
        Assert.Equal(17, report.Head!.Sequence);

        await scene.TamperAsync(database, "UPDATE audit_entries SET action = 'OtherAction' WHERE sequence = 16");
        Assert.StartsWith("unreadable_value:16,unreadable_value:17,entry_changed:16 ", Summary(await AuditScene.CheckAsync(database)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Check_KeptHead_ProvesThatTheEntryIsStillThere()
    {
        var database = await scene.CopyAsync();
        var head = (await AuditScene.CheckAsync(database)).Head!;
        var kept = new KeptHeadInput { Sequence = head.Sequence, Hash = head.Hash.ToUpperInvariant() };
        await using (var factory = new ApiFactory(database))
        {
            using var preparer = AuditScene.Client(factory, AuditScene.Preparer, "Analyst");
            await AuditScene.SendAsync(preparer, HttpMethod.Post, AuditScene.Files, SyntheticFile.Body("ZZ000003"), 201);
        }

        var later = await AuditScene.CheckAsync(database, kept);
        Assert.Equal((0, "Head", 16), (later.FailureCount, later.Groups[^1].Group, later.Head!.Sequence));

        // The last file and all of its entries are gone. Only the head knows.
        await scene.TamperAsync(database, """
            DELETE FROM audit_entries WHERE sequence >= 14; DELETE FROM customer_files WHERE id <> {twice};
            DELETE FROM customer_file_preparers WHERE customer_file_id <> {twice}; DELETE FROM risk_assessments WHERE customer_file_id <> {twice};
            DELETE FROM screening_runs WHERE customer_file_id <> {twice}
            """);
        Assert.Equal(0, (await AuditScene.CheckAsync(database)).FailureCount);
        Assert.Equal("head_missing:15", Summary(await AuditScene.CheckAsync(database, kept)));
        Assert.Equal("head_changed:13", Summary(await AuditScene.CheckAsync(database, new KeptHeadInput { Sequence = 13, Hash = head.Hash })));
    }

    [Theory]
    [InlineData(null, 200, null)]
    [InlineData("{}", 200, null)]
    [InlineData("""{ "sequence": 1 }""", 400, "hash required")]
    [InlineData("""{ "hash": "00" }""", 400, "sequence required,hash invalid")]
    [InlineData("""{ "sequence": 0, "hash": "zz00000000000000000000000000000000000000000000000000000000000000" }""", 400, "sequence invalid,hash invalid")]
    [InlineData("""{ "sequence": 1, "hash": "0000000000000000000000000000000000000000000000000000000000000000" }""", 200, "head_changed")]
    [InlineData("""{ "sequence": 99, "hash": "0000000000000000000000000000000000000000000000000000000000000000" }""", 200, "head_missing")]
    [InlineData("""{ "sequence": "first" }""", 400, "malformed_request")]
    public async Task Check_KeptHeadInTheBody_IsReadOrRefusedWithCodes(string? body, int status, string? expected)
    {
        await using var factory = new ApiFactory(await scene.CopyAsync());
        using var admin = AuditScene.Client(factory, AuditScene.Admin, "Admin");
        using var request = new HttpRequestMessage(HttpMethod.Post, Check)
        {
            Content = body is null ? null : new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };

        using var response = await admin.SendAsync(request, _cancellationToken);

        var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync(_cancellationToken))!;
        Assert.Equal(status, (int)response.StatusCode);
        var codes = answer["errors"]?.AsArray().Select(error => $"{error!["field"]} {error["code"]}")
            ?? answer["failures"]?.AsArray().Select(failure => (string?)failure!["code"]) ?? [(string?)answer["code"]];
        Assert.Equal(expected ?? string.Empty, string.Join(',', codes));
    }

    /// <summary>The check has begun and waits. What is written now is after its moment, and no write waits for it.</summary>
    [Fact]
    public async Task Check_WritesAfterItsSnapshot_AreNotInIt()
    {
        var database = await scene.CopyAsync();
        await using var factory = new ApiFactory(database);
        using var admin = AuditScene.Client(factory, AuditScene.Admin, "Admin");
        using var preparer = AuditScene.Client(factory, AuditScene.Preparer, "Analyst");
        Task<JsonObject> running;
        await using (await HoldListsAsync(database))
        {
            running = AuditScene.SendAsync(admin, HttpMethod.Post, Check, null, 200);
            await WaitingAsync(database, 1);
            await AuditScene.SendAsync(preparer, HttpMethod.Post, AuditScene.Files, SyntheticFile.Body("ZZ000003"), 201);

            // One at a time.
            Assert.Equal("check_running", (string?)(await AuditScene.SendAsync(admin, HttpMethod.Post, Check, null, 409))["code"]);
        }

        var report = await running;
        Assert.Equal((0, 15), ((int)report["failureCount"]!, (int)report["counts"]!["entries"]!));
        Assert.Equal(16, (int)(await AuditScene.SendAsync(admin, HttpMethod.Post, Check, null, 200))["counts"]!["entries"]!);
    }

    [Fact]
    public async Task Check_CancelledRequest_StopsTheWorkAndLetsTheNextOneRun()
    {
        var database = await scene.CopyAsync();
        await using var factory = new ApiFactory(database);
        factory.UseKestrel(0);
        using var admin = AuditScene.Client(factory, AuditScene.Admin, "Admin");
        await using (await HoldListsAsync(database))
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken);
            var running = admin.PostAsync(new Uri(Check, UriKind.Relative), null, cancellation.Token);
            await WaitingAsync(database, 1);

            await cancellation.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
            // The lock is still held, so the query ended because it was cancelled.
            await WaitingAsync(database, 0);
        }

        // The answer to the caller can come before the gate opens.
        HttpStatusCode status;
        do
        {
            using var response = await admin.PostAsync(new Uri(Check, UriKind.Relative), null, _cancellationToken);
            status = response.StatusCode;
        }
        while (status == HttpStatusCode.Conflict);
        Assert.Equal(HttpStatusCode.OK, status);
    }

    [Fact]
    public async Task Check_WhileFilesAreCreatedSubmittedAndDecided_NeverHasAFalseFailure()
    {
        var database = await scene.CopyAsync();
        await using var factory = new ApiFactory(database, settings: new() { ["RateLimiting:SignedInPerMinute"] = "100000" });
        using var admin = AuditScene.Client(factory, AuditScene.Admin, "Admin");
        using var preparer = AuditScene.Client(factory, AuditScene.Preparer, "Analyst");
        using var reviewer = AuditScene.Client(factory, AuditScene.Reviewer, "Reviewer");
        var writing = Parallel.ForAsync(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (number, _) =>
        {
            var file = (Guid)(await AuditScene.SendAsync(preparer, HttpMethod.Post, AuditScene.Files, SyntheticFile.Body($"ZZ1{number:00000}"), 201))["id"]!;
            await AuditScene.SendAsync(preparer, HttpMethod.Post, $"{AuditScene.Files}/{file}/submission", new { version = 1 }, 200);
            object decision = number % 2 == 0
                ? new { version = 2, kind = "Approve" }
                : new { version = 2, kind = "RequestInformation", reason = "Identity" };
            await AuditScene.SendAsync(reviewer, HttpMethod.Post, $"{AuditScene.Files}/{file}/decisions", decision, 200);
            if (number % 2 == 0)
            {
                await AuditScene.SendAsync(preparer, HttpMethod.Post, $"{AuditScene.Files}/{file}/reviews", new { version = 3, reason = "RequestedEarly" }, 200);
            }
        });

        var lengths = new HashSet<int>();
        while (!writing.IsCompleted)
        {
            var report = await AuditScene.SendAsync(admin, HttpMethod.Post, Check, null, 200);
            Assert.Equal("[]", report["failures"]!.ToJsonString());
            lengths.Add((int)report["counts"]!["entries"]!);
        }

        await writing;
        // It ran many times, each at another moment.
        Assert.True(lengths.Count >= 10, $"Only {lengths.Count} different moments.");
        Assert.Equal(715, (int)(await AuditScene.SendAsync(admin, HttpMethod.Post, Check, null, 200))["counts"]!["entries"]!);
    }

    [Fact]
    public async Task Timeline_TwoSubmissionsAndTwoCases_IsInOrderWithoutOtherFiles()
    {
        var database = await scene.CopyAsync();
        await using var factory = new ApiFactory(database);
        using var worker = AuditScene.Client(factory, AuditScene.Worker, "Analyst");

        var page = await TimelineAsync(worker, scene.Twice);

        Assert.Null(page["next"]);
        // It covers the user id, so it would confirm a guess of who it was.
        Assert.All(page["items"]!.AsArray(), item => Assert.Null(item!["hash"]));
        Assert.Equal(
            """
            2 SomebodyElse CustomerFileCreated -:Draft
            3 SomebodyElse CustomerFileSubmitted Draft:Submitted list 1 policy 1
            4 SomebodyElse ReviewCaseOpened -:Open
            5 You ReviewCaseStarted Open:InProgress
            6 You ReviewCaseFinished InProgress:Escalated
            7 SomebodyElse InformationRequested Submitted:InformationRequested
            8 SomebodyElse CustomerFileEdited InformationRequested:InformationRequested
            9 SomebodyElse CustomerFileSubmitted InformationRequested:Submitted list 1 policy 1
            10 SomebodyElse ReviewCaseOpened -:Open
            11 You ReviewCaseStarted Open:InProgress
            12 You ReviewCaseFinished InProgress:Dismissed
            13 SomebodyElse CustomerFileApproved Submitted:Approved
            """.ReplaceLineEndings("\n"),
            string.Join('\n', page["items"]!.AsArray().Select(Line)));
        var first = page["items"]![5 - 2]!;
        Assert.Equal(("ReviewCase", scene.FirstCase, "Analyst"), ((string?)first["subject"], (Guid)first["subjectId"]!, (string?)first["roles"]![0]));
        Assert.Equal([14, 15], Sequences(await TimelineAsync(worker, scene.Waiting)));
        Assert.Equal([13], Sequences(await TimelineAsync(worker, scene.Twice, "?after=12")));
        Assert.Equal("customer_file_not_found",
            (string?)(await AuditScene.SendAsync(worker, HttpMethod.Get, $"{AuditScene.Files}/{Guid.NewGuid()}/timeline", null, 404))["code"]);
    }

    /// <summary>The history does not need a check that passes.</summary>
    [Fact]
    public async Task Timeline_CaseMovedAndEntriesThatCannotBeRead_StillAnswers()
    {
        var database = await scene.CopyAsync();
        await scene.TamperAsync(database, "UPDATE review_cases SET customer_file_id = gen_random_uuid() WHERE id = {case1}");
        await scene.TamperAsync(database, """
            UPDATE audit_entries SET action = 'Zyxwina', state_before = 'Zyxwina', state_after = 'Zyxwina', actor_roles = 'Zyxwina,Analyst'
            WHERE sequence = 8
            """);
        await scene.TamperAsync(database, "UPDATE audit_entries SET entity_type = 'Zyxwina' WHERE sequence = 14");
        await using var factory = new ApiFactory(database);
        using var guest = AuditScene.Client(factory, AuditScene.Guest);
        using var admin = AuditScene.Client(factory, AuditScene.Admin, "Admin");

        var page = await TimelineAsync(guest, scene.Twice);

        Assert.Equal([2, 3, 7, 8, 9, 10, 11, 12, 13], Sequences(page));
        Assert.Equal("8 SomebodyElse ? -:-", Line(page["items"]![3]));
        Assert.Equal("""["Analyst"]""", page["items"]![3]!["roles"]!.ToJsonString());
        var trail = await AuditScene.SendAsync(admin, HttpMethod.Get, Entries, null, 200);
        Assert.Equal(Enumerable.Range(1, 15).Reverse(), Sequences(trail));
        Assert.Null(trail["items"]![1]!["subject"]);
        Assert.All(trail["items"]!.AsArray(), item => Assert.Equal(64, ((string?)item!["hash"])!.Length));
        Assert.DoesNotContain("Zyxwina", trail.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Entries_MoreThanAPage_GoOnWhereThePageEnded()
    {
        await using var factory = new ApiFactory(await scene.CopyAsync());
        using var admin = AuditScene.Client(factory, AuditScene.Admin, "Admin");
        using var preparer = AuditScene.Client(factory, AuditScene.Preparer, "Analyst");
        for (var version = 1; version <= 55; version++)
        {
            var body = SyntheticFile.Body("ZZ000003", version == 1 ? null : version - 1);
            await AuditScene.SendAsync(
                preparer, version == 1 ? HttpMethod.Post : HttpMethod.Put,
                version == 1 ? AuditScene.Files : $"{AuditScene.Files}/{await NewestAsync(admin)}", body, version == 1 ? 201 : 200);
        }

        var file = await NewestAsync(admin);
        var first = await AuditScene.SendAsync(admin, HttpMethod.Get, Entries, null, 200);
        var second = await AuditScene.SendAsync(admin, HttpMethod.Get, $"{Entries}?after={first["next"]}", null, 200);
        Assert.Equal(Enumerable.Range(1, 70).Reverse(), Sequences(first).Concat(Sequences(second)));
        Assert.Null(second["next"]);

        var history = await TimelineAsync(preparer, file);
        Assert.Equal(Enumerable.Range(16, 55), Sequences(history).Concat(Sequences(await TimelineAsync(preparer, file, $"?after={history["next"]}"))));
    }

    [Theory]
    [InlineData(null, 401, 401)]
    [InlineData("", 200, 403)]
    [InlineData("Analyst", 200, 403)]
    [InlineData("Reviewer", 200, 403)]
    [InlineData("Admin", 200, 200)]
    public async Task Endpoints_EachRole_AnswerWithoutUsersAndValuesOfTheCustomer(string? roles, int timeline, int trail)
    {
        await using var factory = new ApiFactory(await scene.CopyAsync());
        using var client = roles is null
            ? factory.CreateClient()
            : AuditScene.Client(factory, AuditScene.Admin, roles.Split(',', StringSplitOptions.RemoveEmptyEntries));

        string[] answers =
        [
            (await AuditScene.SendAsync(client, HttpMethod.Get, $"{AuditScene.Files}/{scene.Twice}/timeline", null, timeline)).ToJsonString(),
            (await AuditScene.SendAsync(client, HttpMethod.Get, Entries, null, trail)).ToJsonString(),
            (await AuditScene.SendAsync(client, HttpMethod.Post, Check, null, trail)).ToJsonString(),
        ];

        string[] values = [.. _users, "Quiladran", "Wexustra", "1990-02-03", AuditScene.Number[^4..]];
        SearchedValue.AssertNotByChance(values);
        Assert.All(values, value => Assert.All(answers, answer => Assert.DoesNotContain(value, answer, StringComparison.OrdinalIgnoreCase)));
    }

    private static async Task<Guid> NewestAsync(HttpClient client) =>
        (Guid)(await AuditScene.SendAsync(client, HttpMethod.Get, AuditScene.Files, null, 200))["items"]![0]!["id"]!;

    private static Task<JsonObject> TimelineAsync(HttpClient client, Guid file, string query = "") =>
        AuditScene.SendAsync(client, HttpMethod.Get, $"{AuditScene.Files}/{file}/timeline{query}", null, 200);

    private static IEnumerable<int> Sequences(JsonObject page) => page["items"]!.AsArray().Select(item => (int)item!["sequence"]!);

    private static string Line(JsonNode? item) =>
        $"{item!["sequence"]} {item["by"]} {item["action"]?.ToString() ?? "?"} {item["stateBefore"]?.ToString() ?? "-"}:{item["stateAfter"]?.ToString() ?? "-"}"
        + (item["listVersion"] is { } list ? $" list {list} policy {item["policyVersion"]}" : string.Empty);

    private static string Summary(AuditCheckReport report)
    {
        var codes = string.Join(',', report.Failures.Select(failure => failure.Code + (failure.Sequence is null ? null : $":{failure.Sequence}")));
        var notChecked = string.Join(',', report.Groups.Where(group => group.NotChecked > 0).Select(group => $"{group.Group} {group.NotChecked}"));
        return notChecked.Length == 0 ? codes : $"{codes} | {notChecked}";
    }

    /// <summary>The check reads this table after it has taken its snapshot, and nothing that the tests write needs it.</summary>
    private static async Task<NpgsqlConnection> HoldListsAsync(string database)
    {
        var holder = await Database.OpenAsync(database);
        await using var hold = new NpgsqlCommand("BEGIN; LOCK TABLE screening_entries IN ACCESS EXCLUSIVE MODE", holder);
        await hold.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return holder;
    }

    private async Task WaitingAsync(string database, long expected)
    {
        while (await Database.ScalarAsync<long>(database,
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'") != expected)
        {
            await Task.Delay(20, _cancellationToken);
        }
    }
}
