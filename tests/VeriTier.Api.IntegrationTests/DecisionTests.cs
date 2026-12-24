using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using VeriTier.Adapters.Persistence;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Decisions through the api, four-eyes and their audit trail. Every test has its own database.</summary>
public sealed class DecisionTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Files = "/api/v1/customer-files";
    private const string Cases = "/api/v1/cases";

    /// <summary>The waiting files come without a state.</summary>
    private const string Waiting = "/api/v1/decisions";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly List<string> _users = [];
    private string _database = null!;
    private ApiFactory _factory = null!;
    private HttpClient _preparer = null!;
    private HttpClient _worker = null!;
    private HttpClient _analyst = null!;
    private HttpClient _reviewer = null!;
    private HttpClient _admin = null!;
    private HttpClient _guest = null!;
    private int _number;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CreateDatabaseAsync();
        _factory = new ApiFactory(_database, settings: new() { ["RateLimiting:SignedInPerMinute"] = "100000" });
        _preparer = Client(1, "Analyst");
        _worker = Client(2, "Analyst");
        _analyst = Client(3, "Analyst");
        _reviewer = Client(4, "Reviewer");
        _admin = Client(5, "Admin");
        _guest = Client(6);
        await SendAsync(_admin, HttpMethod.Post, "/api/v1/screening-lists", new { edition = "2026-12" }, 201);
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Approve_CleanFileByAnotherAnalyst_SavesTheFileTheDecisionAndTheEntry()
    {
        var file = await SubmitAsync(Body());
        var next = await NextReviewAsync(file);

        var answer = await DecideAsync(_analyst, file, 2, "Approve", null, 200);

        Assert.Equal(("Approved", 3, next), ((string?)answer["status"], (int)answer["version"]!, (string?)answer["nextReviewOn"]));
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(36).ToString("yyyy-MM-dd", null), next);
        Assert.True(JsonNode.DeepEquals(answer, await GetAsync($"{Files}/{file}")));
        Assert.Equal($"CustomerFileApproved:Submitted:Approved:{User(3)}", await LastEntryAsync());
        var decision = Assert.Single(await DecisionsAsync(file, _analyst));
        Assert.Equal(("Approve", null, false, true, next), (
            (string?)decision["kind"], (string?)decision["reason"], (bool)decision["statement"]!, (bool)decision["byYou"]!,
            (string?)decision["nextReviewOn"]));
        Assert.False((bool)Assert.Single(await DecisionsAsync(file, _guest))["byYou"]!);
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));

        await ProblemAsync(DecideAsync(_reviewer, file, 3, "Reject", "RiskTooHigh", 409), "not_submitted");
        await ProblemAsync(SendAsync(_preparer, HttpMethod.Put, $"{Files}/{file}", Edited(3), 409), "not_a_draft");
        await ProblemAsync(SendAsync(_preparer, HttpMethod.Post, $"{Files}/{file}/submission", new { version = 3 }, 409), "not_a_draft");
    }

    [Fact]
    public async Task Reject_ConfirmedSanctionsMatch_IsTheOnlyDecision()
    {
        var file = await FinishedAsync(SanctionsBody(), "ConfirmedMatch");

        Assert.Equal("sanctions_match ok sanctions_match", await OptionsAsync(_reviewer, file));
        await ProblemAsync(DecideAsync(_reviewer, file, 2, "Approve", null, 409), "sanctions_match");
        await ProblemAsync(DecideAsync(_reviewer, file, 2, "RequestInformation", "Identity", 409), "sanctions_match");
        Assert.Equal("reason invalid", Errors(await DecideAsync(_reviewer, file, 2, "Reject", "RiskTooHigh", 400)));
        Assert.Equal("Rejected", (string?)(await DecideAsync(_reviewer, file, 2, "Reject", "ConfirmedSanctionsMatch", 200))["status"]);

        Assert.Equal($"CustomerFileRejected:Submitted:Rejected:{User(4)}", await LastEntryAsync());
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
    }

    [Fact]
    public async Task Approve_ConfirmedPep_IsReviewedInTwelveMonthsAndKeepsItsTier()
    {
        var file = await FinishedAsync(WeakBody(), "ConfirmedMatch");

        await DecideAsync(_reviewer, file, 2, "Approve", null, 200);

        var details = await GetAsync($"{Files}/{file}");
        Assert.Equal(
            ("Standard", DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(12).ToString("yyyy-MM-dd", null)),
            ((string?)details["tier"], (string?)details["nextReviewOn"]));
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
    }

    [Fact]
    public async Task Approve_UnclearHit_NeedsTheStatementAndStoresIt()
    {
        var file = await FinishedAsync(WeakBody(), "Unclear");

        Assert.Equal("statement required", Errors(await DecideAsync(_reviewer, file, 2, "Approve", null, 400)));
        await DecideAsync(_reviewer, file, 2, "Approve", null, 200, statement: true);

        Assert.True((bool)Assert.Single(await DecisionsAsync(file, _guest))["statement"]!);
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
    }

    [Fact]
    public async Task Decide_UnreadableOrUnknown_IsRefusedWithACode()
    {
        var file = await SubmitAsync(Body());

        Assert.Equal("version required,kind required", Errors(await SendAsync(_analyst, HttpMethod.Post, $"{Files}/{file}/decisions", new { }, 400)));
        Assert.Equal("kind invalid,reason invalid", Errors(await DecideAsync(_analyst, file, 2, "approve", "0", 400)));
        await ProblemAsync(DecideAsync(_analyst, file, 1, "Approve", null, 409), "stale_version");
        var unknown = Guid.CreateVersion7();
        await ProblemAsync(DecideAsync(_analyst, unknown, 1, "Approve", null, 404), "customer_file_not_found");
        await ProblemAsync(SendAsync(_guest, HttpMethod.Get, $"{Files}/{unknown}/decisions", null, 404), "customer_file_not_found");
        await ProblemAsync(SendAsync(_guest, HttpMethod.Get, $"{Files}/{unknown}/decision-options", null, 404), "customer_file_not_found");
        Assert.Empty(await DecisionsAsync(file, _guest));
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
    }

    [Theory]
    [InlineData("audit_entries", "sequence < 3")]
    [InlineData("customer_file_decisions", "kind = 'none'")]
    [InlineData("customer_files", "status = 'Submitted'")]
    public async Task Decide_OnePartCannotBeSaved_SavesNothing(string table, string check)
    {
        var file = await SubmitAsync(Body());
        // The list was published before, so there are three entries.
        await Database.ExecuteAsync(_database, $"ALTER TABLE {table} ADD CONSTRAINT synthetic_failure CHECK ({check}) NOT VALID");

        await DecideAsync(_analyst, file, 2, "Approve", null, 500);

        await Database.ExecuteAsync(_database, $"ALTER TABLE {table} DROP CONSTRAINT synthetic_failure");
        Assert.Equal("Submitted", (string?)(await GetAsync($"{Files}/{file}"))["status"]);
        Assert.Empty(await DecisionsAsync(file, _guest));
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Decide_TwiceAtOnce_OneWinsAndTheOtherIsStale(bool samePerson)
    {
        var file = await SubmitAsync(Body());

        var answers = await Database.RaceAsync(_database, UnitOfWork.AdvisoryLockKey,
            () => PostAsync(_analyst, $"{Files}/{file}/decisions", new { version = 2, kind = "Approve" }),
            () => PostAsync(samePerson ? _analyst : _reviewer, $"{Files}/{file}/decisions", new { version = 2, kind = "Reject", reason = "RiskTooHigh" }));

        Assert.Equal(["200 -", "409 stale_version"], answers.Order(StringComparer.Ordinal));
        Assert.Single(await DecisionsAsync(file, _guest));
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
    }

    /// <summary>An edit or a submission and a decision are never both valid for one version, so one of them waits at the lock.</summary>
    [Fact]
    public async Task DecideEditAndSubmit_OneHeldAtTheLock_TheOtherIsRefused()
    {
        var file = await SubmitAsync(Body());
        Func<Task<string>> Decide(int version) => () => PostAsync(
            _reviewer, $"{Files}/{file}/decisions", new { version, kind = "RequestInformation", reason = "Identity" });
        Func<Task<string>> Edit(int version) => () => AnswerAsync(_preparer, HttpMethod.Put, $"{Files}/{file}", Edited(version));
        Func<Task<string>> Submit(int version) => () => PostAsync(_preparer, $"{Files}/{file}/submission", new { version });

        // The decision has not committed, so for the others the file is still submitted.
        Assert.Equal(("200 -", "409 not_a_draft"), await HeldAsync(Decide(2), Edit(2)));
        Assert.Equal(("200 -", "409 not_submitted"), await HeldAsync(Edit(3), Decide(3)));
        Assert.Equal(("200 -", "409 not_submitted"), await HeldAsync(Submit(4), Decide(4)));
        Assert.Equal(("200 -", "409 not_a_draft"), await HeldAsync(Decide(5), Submit(5)));

        Assert.Equal(2, (await DecisionsAsync(file, _guest)).Count);
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));

        Task<(string, string)> HeldAsync(Func<Task<string>> held, Func<Task<string>> other) =>
            Database.WhileHeldAsync(_database, UnitOfWork.AdvisoryLockKey, held, other);
    }

    [Fact]
    public async Task WholeRound_RequestEditSubmitNewCaseApprove_KeepsFourEyesOverBothCases()
    {
        var file = await FinishedAsync(WeakBody(), "Unclear");
        var first = await CaseOfAsync(file);
        await DecideAsync(_reviewer, file, 2, "RequestInformation", "Identity", 200);
        Assert.Equal(("InformationRequested", "Standard"), await StateAsync(file));

        var edited = WeakBody();
        edited["version"] = 3;
        edited["occupation"] = "Salaried";
        Assert.Equal("InformationRequested", (string?)(await SendAsync(_preparer, HttpMethod.Put, $"{Files}/{file}", edited, 200))["status"]);
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
        await SendAsync(_preparer, HttpMethod.Post, $"{Files}/{file}/submission", new { version = 4 }, 200);

        // The preparer works the second case, so only the first one has the other worker.
        var second = await CaseOfAsync(file);
        Assert.NotEqual(first, second);
        await ProblemAsync(DecideAsync(_reviewer, file, 5, "Approve", null, 409), "case_not_finished");
        await FinishAsync(_preparer, second, "FalsePositive");
        await ProblemAsync(DecideAsync(_worker, file, 5, "Approve", null, 403), "worked_by_you");
        await ProblemAsync(DecideAsync(_preparer, file, 5, "Approve", null, 403), "prepared_by_you");
        await DecideAsync(_analyst, file, 5, "Approve", null, 200);

        Assert.Equal(["Approve", "RequestInformation"], (await DecisionsAsync(file, _guest)).Select(item => (string?)item["kind"]));
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
    }

    /// <summary>The values of the customer are beside the hits only while they are the ones that were screened.</summary>
    [Fact]
    public async Task Case_FileSentBackEditedAndSubmittedAgain_DoesNotSendTheValuesOfTheCustomer()
    {
        var file = await FinishedAsync(WeakBody(), "Unclear");
        var first = await CaseOfAsync(file);
        Assert.Equal((true, false, "Submitted"), await CustomerAsync(first));
        var hits = (await GetAsync($"{Cases}/{first}"))["hits"]!.ToJsonString();

        await DecideAsync(_reviewer, file, 2, "RequestInformation", "Identity", 200);
        Assert.Equal((false, false, "InformationRequested"), await CustomerAsync(first));

        // The date of birth of the entry, which the run found different.
        var edited = WeakBody();
        edited["version"] = 3;
        edited["dateOfBirth"] = "1972-12-19";
        await SendAsync(_preparer, HttpMethod.Put, $"{Files}/{file}", edited, 200);
        Assert.Equal((false, false, "InformationRequested"), await CustomerAsync(first));

        await SendAsync(_preparer, HttpMethod.Post, $"{Files}/{file}/submission", new { version = 4 }, 200);
        var second = await CaseOfAsync(file);
        Assert.Equal((false, true, "Submitted"), await CustomerAsync(first));
        Assert.Equal((true, false, "Submitted"), await CustomerAsync(second));
        // The results, the entries and the findings of the first case stay.
        Assert.Equal(hits, (await GetAsync($"{Cases}/{first}"))["hits"]!.ToJsonString());

        async Task<(bool HasCustomer, bool IsEarlier, string? FileStatus)> CustomerAsync(Guid id)
        {
            var details = await GetAsync($"{Cases}/{id}");
            var text = details.ToJsonString();
            if (details["customer"] is null)
            {
                Assert.DoesNotContain("1990-02-03", text, StringComparison.Ordinal);
                Assert.DoesNotContain("givenName", text, StringComparison.Ordinal);
            }

            return (details["customer"] is not null, (bool)details["isEarlierSubmission"]!, (string?)details["fileStatus"]);
        }
    }

    [Fact]
    public async Task Waiting_FiltersAndPages_IsInTheOrderOfSubmission()
    {
        var second = await CreateAsync(Body());
        var first = await CreateAsync(Body());
        await SubmitAsync(first);
        await SubmitAsync(second);
        await CreateAsync(Body());
        var unfinished = await SubmitAsync(WeakBody());
        var escalated = await FinishedAsync(PepBody());
        var decided = await SubmitAsync(Body());
        await DecideAsync(_analyst, decided, 2, "Approve", null, 200);

        Assert.Equal(new[] { first, second, escalated }, await IdsAsync(""));
        Assert.Equal(new[] { escalated }, await IdsAsync("?tier=Enhanced"));
        Assert.Empty(await IdsAsync("?tier=Standard"));
        Assert.Equal("tier invalid", Errors(await SendAsync(_guest, HttpMethod.Get, $"{Waiting}?tier=enhanced", null, 400)));
        Assert.Equal(["", "", "Escalated"], (await ItemsAsync("")).Select(item => (string?)item["caseOutcome"] ?? ""));

        // A file that was submitted again goes to the end, and a missing case is not finished.
        await DecideAsync(_analyst, first, 2, "RequestInformation", "Document", 200);
        Assert.Equal(new[] { second, escalated }, await IdsAsync(""));
        await SendAsync(_preparer, HttpMethod.Post, $"{Files}/{first}/submission", new { version = 3 }, 200);
        await Database.ExecuteAsync(_database, $"DELETE FROM review_cases WHERE customer_file_id = '{unfinished}'");
        Assert.Equal(new[] { second, escalated, first }, await IdsAsync(""));

        // One more than a page.
        for (var count = 3; count < 51; count++)
        {
            await SubmitAsync(Body());
        }

        var page = await GetAsync(Waiting);
        Assert.Equal(50, page["items"]!.AsArray().Count);
        var rest = await GetAsync($"{Waiting}?after={page["next"]}");
        Assert.Single(rest["items"]!.AsArray());
        Assert.Null(rest["next"]);
        Assert.Equal(51, page["items"]!.AsArray().Concat(rest["items"]!.AsArray()).Select(item => (Guid)item!["id"]!).Distinct().Count());

        async Task<List<JsonObject>> ItemsAsync(string query) =>
            [.. (await GetAsync($"{Waiting}{query}"))["items"]!.AsArray().Select(item => item!.AsObject())];
        async Task<IEnumerable<Guid>> IdsAsync(string query) => (await ItemsAsync(query)).Select(item => (Guid)item["id"]!);
    }

    [Theory]
    [InlineData(null, 401, 401)]
    [InlineData("", 200, 403)]
    [InlineData("Analyst", 200, 200)]
    [InlineData("Reviewer", 200, 200)]
    [InlineData("Admin", 200, 403)]
    [InlineData("Admin,Analyst", 200, 200)]
    public async Task Endpoints_EachRole_ReadOrDecideAsAllowed(string? roles, int read, int decide)
    {
        var file = await SubmitAsync(Body());
        using var client = roles is null
            ? _factory.CreateClient()
            : Client(9, roles.Split(',', StringSplitOptions.RemoveEmptyEntries));

        await SendAsync(client, HttpMethod.Get, Waiting, null, read);
        await SendAsync(client, HttpMethod.Post, $"{Waiting}/search", new { text = "zyx" }, read);
        await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/decision-options", null, read);
        await DecideAsync(client, file, 2, "Approve", null, decide);
        await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/decisions", null, read);
    }

    [Fact]
    public async Task OptionsAndCommand_EveryFileUserAndKind_NeverDisagree()
    {
        using var both = Client(7, "Admin", "Reviewer");
        using var preparingReviewer = Client(8, "Reviewer");
        var approved = await SubmitAsync(Body());
        await DecideAsync(_analyst, approved, 2, "Approve", null, 200);
        var sentBack = await SubmitAsync(Body());
        await DecideAsync(_analyst, sentBack, 2, "RequestInformation", "Identity", 200);
        var started = await SubmitAsync(WeakBody());
        await SendAsync(_worker, HttpMethod.Post, $"{Cases}/{await CaseOfAsync(started)}/start", new { version = 1 }, 200);
        Guid[] files =
        [
            await CreateAsync(Body()),
            await SubmitAsync(Body()),
            await SubmitAsync(WeakBody()),
            started,
            await FinishedAsync(WeakBody(), "FalsePositive"),
            await FinishedAsync(WeakBody(), "Unclear"),
            await FinishedAsync(WeakBody(), "ConfirmedMatch"),
            await FinishedAsync(SanctionsBody(), "ConfirmedMatch"),
            await FinishedAsync(SanctionsBody(), "Unclear"),
            await FinishedAsync(PepBody()),
            await SubmitAsync(await CreateAsync(PepBody(), preparingReviewer), preparingReviewer),
            approved,
            sentBack,
        ];
        var seen = new HashSet<string>();
        foreach (var file in files)
        {
            var version = (int)(await GetAsync($"{Files}/{file}"))["version"]!;
            foreach (var client in new[] { _preparer, _worker, _analyst, _reviewer, both, preparingReviewer, _admin, _guest })
            {
                var options = (await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/decision-options", null, 200))["options"]!.AsArray();
                Assert.Equal(3, options.Count);
                foreach (var option in options)
                {
                    var refusal = (string?)option!["refusal"];
                    var answer = await PostAsync(client, $"{Files}/{file}/decisions", new
                    {
                        version,
                        kind = (string?)option["kind"],
                        reason = (string?)option["reasons"]!.AsArray().FirstOrDefault(),
                        statement = (bool)option["needsStatement"]!,
                    });
                    if (client == _admin || client == _guest)
                    {
                        // The policy answers before the rule.
                        Assert.NotNull(refusal);
                        Assert.Equal("403 -", answer);
                    }
                    else
                    {
                        Assert.Equal(refusal ?? "-", answer.Split(' ')[1]);
                        Assert.Equal(refusal is null, answer.StartsWith("200", StringComparison.Ordinal));
                    }

                    seen.Add(refusal ?? "ok");
                    if (refusal is null)
                    {
                        // As it was, for the next one. The trail keeps the entry, so there is no check at the end.
                        await Database.ExecuteAsync(_database, $"""
                            DELETE FROM customer_file_decisions WHERE customer_file_id = '{file}';
                            UPDATE customer_files SET status = 'Submitted', version = {version}, next_review_on = NULL WHERE id = '{file}'
                            """);
                    }
                }
            }
        }

        Assert.Equal(
            "case_not_finished,needs_reviewer,not_submitted,ok,prepared_by_you,read_only,sanctions_match,worked_by_you",
            string.Join(',', seen.Order(StringComparer.Ordinal)));
    }

    /// <summary>One database with the demo data and every kind of decision. Each change is found, and undone before the next.</summary>
    [Fact]
    public async Task Check_SeededDatabaseWithEveryDecision_VerifiesAndFindsEachChange()
    {
        Assert.Equal(0, await SeedCommand.RunAsync(_factory.Services, dryRun: false, TextWriter.Null));
        var clean = (await GetAsync(Waiting))["items"]!.AsArray().Select(item => (Guid)item!["id"]!).ToArray();
        await DecideAsync(_analyst, clean[0], 2, "Approve", null, 200);
        await DecideAsync(_reviewer, clean[1], 2, "Reject", "RiskTooHigh", 200);
        await DecideAsync(_reviewer, clean[2], 2, "RequestInformation", "Residence", 200);
        await DecideAsync(_reviewer, clean[3], 2, "RequestInformation", "Document", 200);
        await SendAsync(_preparer, HttpMethod.Post, $"{Files}/{clean[3]}/submission", new { version = 3 }, 200);
        var sanctions = await FinishedAsync(SanctionsBody(), "ConfirmedMatch");
        await DecideAsync(_reviewer, sanctions, 2, "Reject", "ConfirmedSanctionsMatch", 200);
        var unclear = await FinishedAsync(WeakBody(), "Unclear");
        await DecideAsync(_reviewer, unclear, 2, "Approve", null, 200, statement: true);
        Assert.Empty(await AuditCheck.RunAsync(_factory.Services));

        var (approved, rejected, sentBack, again) = (clean[0], clean[1], clean[2], clean[3]);
        const string decisions = "UPDATE customer_file_decisions SET";
        await FindsAsync("decision_changed", rejected, $"{decisions} reason = 'InformationNotReliable'", $"{decisions} reason = 'RiskTooHigh'");
        await FindsAsync("decision_changed", approved, $"{decisions} decided_by = '{User(4)}'", $"{decisions} decided_by = '{User(3)}'");
        await FindsAsync("decision_changed", approved, $"{decisions} decided_at = decided_at + interval '1 day'", $"{decisions} decided_at = decided_at - interval '1 day'");
        await FindsAsync("decision_changed", approved, $"{decisions} next_review_on = next_review_on + 1", $"{decisions} next_review_on = next_review_on - 1");
        await FindsAsync("next_review_differs", approved, $"{decisions} next_review_on = next_review_on + 1", $"{decisions} next_review_on = next_review_on - 1");
        await FindsAsync("decision_changed", unclear, $"{decisions} statement = false", $"{decisions} statement = true");
        await FindsAsync("decision_unmatched", rejected, $"{decisions} kind = 'Approve'", $"{decisions} kind = 'Reject'");
        const string files = "UPDATE customer_files SET";
        await FindsAsync("file_state_differs", rejected, $"{files} status = 'Approved'", $"{files} status = 'Rejected'", "id");
        await FindsAsync("file_state_differs", sentBack, $"{files} status = 'Submitted'", $"{files} status = 'InformationRequested'", "id");
        await FindsAsync("file_state_differs", again, $"{files} status = 'InformationRequested'", $"{files} status = 'Submitted'", "id");
        await FindsAsync("next_review_differs", approved, $"{files} next_review_on = next_review_on + 1", $"{files} next_review_on = next_review_on - 1", "id");
        await FindsAsync("next_review_differs", rejected, $"{files} next_review_on = '2027-01-01'", $"{files} next_review_on = NULL", "id");
        await Database.ExecuteAsync(_database, $"DELETE FROM customer_file_decisions WHERE customer_file_id = '{approved}'");
        Assert.Contains($"decision_unmatched {approved}", await AuditCheck.RunAsync(_factory.Services));

        async Task FindsAsync(string problem, Guid file, string change, string undo, string key = "customer_file_id")
        {
            await Database.ExecuteAsync(_database, $"{change} WHERE {key} = '{file}'");
            Assert.Contains($"{problem} {file}", await AuditCheck.RunAsync(_factory.Services));
            await Database.ExecuteAsync(_database, $"{undo} WHERE {key} = '{file}'");
            Assert.Empty(await AuditCheck.RunAsync(_factory.Services));
        }
    }

    /// <summary>The rule reads the preparers. Without their row it lets one decide, and only the trail still knows.</summary>
    [Theory]
    [InlineData("created")]
    [InlineData("edited")]
    [InlineData("submitted")]
    public async Task Check_DecidedByAPreparer_IsFoundInTheTrail(string how)
    {
        var (creator, editor, submitter) = (how == "created" ? _reviewer : _preparer, how == "edited" ? _reviewer : _preparer, how == "submitted" ? _reviewer : _preparer);
        var file = await CreateAsync(Body(), creator);
        await SendAsync(editor, HttpMethod.Put, $"{Files}/{file}", Edited(1), 200);
        await SendAsync(submitter, HttpMethod.Post, $"{Files}/{file}/submission", new { version = 2 }, 200);
        await ProblemAsync(DecideAsync(_reviewer, file, 3, "Approve", null, 403), "prepared_by_you");
        await Database.ExecuteAsync(_database, $"DELETE FROM customer_file_preparers WHERE user_id = '{User(4)}'");

        await DecideAsync(_reviewer, file, 3, "Approve", null, 200);

        Assert.Equal([$"preparers_differ {file}", $"four_eyes_broken {file}"], await AuditCheck.RunAsync(_factory.Services));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Check_DecidedByAWorker_IsFoundEvenWhenTheCaseIsMoved(bool wasStarter)
    {
        var file = await SubmitAsync(WeakBody());
        var reviewCase = await CaseOfAsync(file);
        await SendAsync(wasStarter ? _reviewer : _worker, HttpMethod.Post, $"{Cases}/{reviewCase}/start", new { version = 1 }, 200);
        await SendAsync(wasStarter ? _worker : _reviewer, HttpMethod.Post, $"{Cases}/{reviewCase}/findings",
            Findings(await GetAsync($"{Cases}/{reviewCase}"), "FalsePositive"), 200);
        await ProblemAsync(DecideAsync(_reviewer, file, 2, "Approve", null, 403), "worked_by_you");

        // Somebody else for a moment, so that the rule lets the worker decide.
        var column = wasStarter ? "started_by" : "finished_by";
        await Database.ExecuteAsync(_database, $"UPDATE review_cases SET {column} = '{User(9)}'");
        await DecideAsync(_reviewer, file, 2, "Approve", null, 200);
        await Database.ExecuteAsync(_database, $"UPDATE review_cases SET {column} = '{User(4)}'");
        Assert.Equal([$"four_eyes_broken {file}"], await AuditCheck.RunAsync(_factory.Services));

        // The case now says that it belongs to another file. With and without the assessment of that file.
        var other = await SubmitAsync(Body());
        await Database.ExecuteAsync(_database, $"UPDATE review_cases SET customer_file_id = '{other}'");
        Assert.Contains($"four_eyes_unproven {reviewCase}", await AuditCheck.RunAsync(_factory.Services));
        await Database.ExecuteAsync(_database, $"""
            UPDATE review_cases SET risk_assessment_id = (SELECT id FROM risk_assessments WHERE customer_file_id = '{other}')
            """);
        Assert.Contains($"four_eyes_unproven {reviewCase}", await AuditCheck.RunAsync(_factory.Services));
    }

    private static string User(int number) => $"00000000-0000-4000-8000-0000000000{number + 0xc0:x2}";

    private static JsonObject Body(string given = "Zyxwina", string family = "Testperson", string born = "1990-02-03", string nationality = "PE")
    {
        var body = SyntheticFile.Body(null, givenName: given);
        body["familyName"] = family;
        body["dateOfBirth"] = born;
        body["nationality"] = nationality;
        return body;
    }

    /// <summary>SAN-0002 with its date of birth and one of its nationalities.</summary>
    private static JsonObject SanctionsBody() => Body("Quilovidran", "Tarvulund", "1971-11-02", "CL");

    /// <summary>The second name of PEP-0004 and another date of birth: Standard, with a case.</summary>
    private static JsonObject WeakBody() => Body("Quiladran", "Wexustra-Besomiro");

    /// <summary>Enhanced without a hit.</summary>
    private static JsonObject PepBody()
    {
        var body = Body();
        body["isPoliticallyExposed"] = true;
        return body;
    }

    private static JsonObject Edited(int version)
    {
        var body = Body();
        body["version"] = version;
        return body;
    }

    private static JsonObject Findings(JsonObject details, string? finding) => new()
    {
        ["version"] = 2,
        ["findings"] = new JsonArray([.. details["hits"]!.AsArray().Select(hit => new JsonObject
        {
            ["reference"] = (string?)hit!["reference"],
            ["finding"] = finding,
            ["reason"] = finding == "FalsePositive" ? "DifferentDateOfBirth" : null,
        })]),
    };

    private static string Errors(JsonObject problem) =>
        string.Join(',', problem["errors"]!.AsArray().Select(error => $"{error!["field"]} {error["code"]}"));

    private static async Task ProblemAsync(Task<JsonObject> answer, string code) => Assert.Equal(code, (string?)(await answer)["code"]);

    private HttpClient Client(int number, params string[] roles)
    {
        _users.Add(User(number));
        return _factory.CreateClient().WithToken(TestTokens.Create(User(number), roles: roles));
    }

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
        Assert.True((HttpStatusCode)expected == response.StatusCode, $"{method} {path}: {response.StatusCode} {text}");
        Assert.All(_users, user => Assert.DoesNotContain(user, text, StringComparison.OrdinalIgnoreCase));
        return text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject();
    }

    private Task<JsonObject> GetAsync(string path) => SendAsync(_guest, HttpMethod.Get, path, null, 200);

    private Task<JsonObject> DecideAsync(
        HttpClient client, Guid file, int version, string kind, string? reason, int expected, bool? statement = null) =>
        SendAsync(client, HttpMethod.Post, $"{Files}/{file}/decisions", new { version, kind, reason, statement }, expected);

    private Task<string> PostAsync(HttpClient client, string path, object body) => AnswerAsync(client, HttpMethod.Post, path, body);

    /// <summary>The status and the code of the failure, or "-".</summary>
    private async Task<string> AnswerAsync(HttpClient client, HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        using var response = await client.SendAsync(request, _cancellationToken);
        var text = await response.Content.ReadAsStringAsync(_cancellationToken);
        return $"{(int)response.StatusCode} {(text.Length == 0 ? null : (string?)JsonNode.Parse(text)!["code"]) ?? "-"}";
    }

    private async Task<Guid> CreateAsync(JsonObject body, HttpClient? client = null)
    {
        body["documentNumber"] = $"ZZ{++_number:000000}";
        return (Guid)(await SendAsync(client ?? _preparer, HttpMethod.Post, Files, body, 201))["id"]!;
    }

    private async Task<Guid> SubmitAsync(Guid file, HttpClient? client = null)
    {
        await SendAsync(client ?? _preparer, HttpMethod.Post, $"{Files}/{file}/submission", new { version = 1 }, 200);
        return file;
    }

    private async Task<Guid> SubmitAsync(JsonObject body) => await SubmitAsync(await CreateAsync(body));

    private async Task<Guid> CaseOfAsync(Guid file) => (Guid)(await GetAsync($"{Files}/{file}/case"))["id"]!;

    /// <summary>A submitted file whose case the worker finished with the same finding for every hit.</summary>
    private async Task<Guid> FinishedAsync(JsonObject body, string? finding = null)
    {
        var file = await SubmitAsync(body);
        await FinishAsync(_worker, await CaseOfAsync(file), finding);
        return file;
    }

    private async Task FinishAsync(HttpClient client, Guid reviewCase, string? finding)
    {
        await SendAsync(client, HttpMethod.Post, $"{Cases}/{reviewCase}/start", new { version = 1 }, 200);
        await SendAsync(client, HttpMethod.Post, $"{Cases}/{reviewCase}/findings", Findings(await GetAsync($"{Cases}/{reviewCase}"), finding), 200);
    }

    private async Task<List<JsonObject>> DecisionsAsync(Guid file, HttpClient client) =>
        [.. (await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/decisions", null, 200))["items"]!.AsArray().Select(item => item!.AsObject())];

    private async Task<string> OptionsAsync(HttpClient client, Guid file) => string.Join(' ',
        (await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/decision-options", null, 200))["options"]!.AsArray()
            .Select(option => (string?)option!["refusal"] ?? "ok"));

    private async Task<string?> NextReviewAsync(Guid file) => (string?)
        (await SendAsync(_analyst, HttpMethod.Get, $"{Files}/{file}/decision-options", null, 200))["options"]![0]!["nextReviewOn"];

    private async Task<(string?, string?)> StateAsync(Guid file)
    {
        var details = await GetAsync($"{Files}/{file}");
        return ((string?)details["status"], (string?)details["tier"]);
    }

    private Task<string> LastEntryAsync() => Database.ScalarAsync<string>(_database,
        "SELECT concat_ws(':', action, state_before, state_after, actor_id) FROM audit_entries ORDER BY sequence DESC LIMIT 1");
}
