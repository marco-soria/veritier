using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using VeriTier.Adapters.Persistence;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Reviews of approved files through the api, with a clock that the tests move (ADR-0020). Every test has its own database.</summary>
public sealed class PeriodicReviewTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Files = AuditScene.Files;
    private const string Reviews = "/api/v1/reviews";

    private static readonly DateTimeOffset _start = new(2027, 1, 10, 22, 30, 0, TimeSpan.Zero);

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new(_start);
    private string _database = null!;
    private ApiFactory _factory = null!;
    private HttpClient _preparer = null!;
    private HttpClient _worker = null!;
    private HttpClient _analyst = null!;
    private HttpClient _reviewer = null!;
    private HttpClient _second = null!;
    private HttpClient _guest = null!;
    private int _number;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CreateDatabaseAsync();
        _factory = new ApiFactory(_database, settings: new() { ["RateLimiting:SignedInPerMinute"] = "100000" })
        {
            ConfigureServices = services => services.AddSingleton<TimeProvider>(_clock),
        };
        _preparer = Client(1, "Analyst");
        _worker = Client(2, "Analyst");
        _analyst = Client(3, "Analyst");
        _reviewer = Client(4, "Reviewer");
        _second = Client(7, "Reviewer");
        _guest = Client(6);
        using var admin = Client(5, "Admin");
        await SendAsync(admin, HttpMethod.Post, "/api/v1/screening-lists", new { edition = "2026-12" }, 201);
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Start_ApprovedFile_SavesTheFileTheReviewAndTheEntry()
    {
        var file = await ApprovedAsync();
        var before = await GetAsync($"{Files}/{file}");

        var after = await StartAsync(_analyst, file, 3, "CircumstancesChanged", 200);

        Assert.Equal(("InReview", 4, "2030-01-10"), ((string?)after["status"], (int)after["version"]!, (string?)after["nextReviewOn"]));
        Assert.Equal((string?)before["tier"], (string?)after["tier"]);
        Assert.Equal((int)before["points"]!, (int)after["points"]!);
        Assert.True(JsonNode.DeepEquals(after, await GetAsync($"{Files}/{file}")));
        Assert.Equal($"CircumstancesChanged:2030-01-10:{User(3)}:t", await Database.ScalarAsync<string>(_database, """
            SELECT concat_ws(':', r.reason, r.due_on, r.started_by, r.started_at = e.time AND r.started_at = f.updated_at)
            FROM file_reviews r JOIN customer_files f ON f.id = r.customer_file_id JOIN audit_entries e ON e.entity_id = f.id AND e.action = 'ReviewStarted'
            """));
        Assert.Equal($"ReviewStarted:CustomerFile:Approved:InReview:{User(3)}:32", await Database.ScalarAsync<string>(_database,
            "SELECT concat_ws(':', action, entity_type, state_before, state_after, actor_id, length(evidence_hash)) FROM audit_entries ORDER BY sequence DESC LIMIT 1"));
        foreach (var (client, isYou) in new[] { (_analyst, true), (_guest, false) })
        {
            var options = await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/review-options", null, 200);
            Assert.Equal("not_approved", (string?)options["refusal"]);
            Assert.Null(options["daysUntilDue"]);
            Assert.Equal(
                ("CircumstancesChanged", "2030-01-10", _clock.GetUtcNow(), isYou),
                ((string?)options["current"]!["reason"], (string?)options["current"]!["dueOn"], (DateTimeOffset)options["current"]!["startedAt"]!, (bool)options["current"]!["byYou"]!));
        }

        var entry = (await SendAsync(_analyst, HttpMethod.Get, $"{Files}/{file}/timeline", null, 200))["items"]!.AsArray()[^1]!;
        Assert.Equal(("ReviewStarted", "You", "InReview"), ((string?)entry["action"], (string?)entry["by"], (string?)entry["stateAfter"]));
        await CleanAsync();
    }

    [Theory]
    [InlineData("audit_entries", "sequence < 5")]
    [InlineData("file_reviews", "reason = 'none'")]
    [InlineData("customer_files", "status = 'Approved'")]
    public async Task Start_OnePartCannotBeSaved_SavesNothing(string table, string check)
    {
        // The list, then created, submitted and approved.
        var file = await ApprovedAsync();
        await Database.ExecuteAsync(_database, $"ALTER TABLE {table} ADD CONSTRAINT synthetic_failure CHECK ({check}) NOT VALID");

        await StartAsync(_analyst, file, 3, "RequestedEarly", 500);

        await Database.ExecuteAsync(_database, $"ALTER TABLE {table} DROP CONSTRAINT synthetic_failure");
        Assert.Equal("Approved", (string?)(await GetAsync($"{Files}/{file}"))["status"]);
        Assert.Equal(0, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM file_reviews"));
        await CleanAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Start_TwiceAtOnce_OneWinsAndTheOtherIsStale(bool samePerson)
    {
        var file = await ApprovedAsync();

        var answers = await Database.RaceAsync(_database, UnitOfWork.AdvisoryLockKey,
            () => AnswerAsync(_analyst, file, new { version = 3, reason = "RequestedEarly" }),
            () => AnswerAsync(samePerson ? _analyst : _reviewer, file, new { version = 3, reason = "CircumstancesChanged" }));

        Assert.Equal(["200 -", "409 stale_version"], answers.Order(StringComparer.Ordinal));
        Assert.Equal(1, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM file_reviews"));
        await CleanAsync();
    }

    /// <summary>Two rounds with nothing changed. The date always comes from the newest approval.</summary>
    [Fact]
    public async Task WholeRound_DueReviewSubmittedWithoutAChange_GetsANewDateAndKeepsTheStarterOut()
    {
        var file = await ApprovedAsync();
        Assert.Equal("Later 1096", await QueueAsync());
        _clock.SetUtcNow(new DateTimeOffset(2030, 1, 9, 23, 59, 59, TimeSpan.Zero));
        Assert.Equal("Within90Days 1", await QueueAsync());
        Assert.Equal("CircumstancesChanged,RequestedEarly", await ReasonsAsync(_analyst, file));
        await CodesAsync(StartAsync(_analyst, file, 3, "Due", 400), "reason invalid");

        // One second later it is the day. A page that is still open has the reasons of the day before.
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("Overdue 0", await QueueAsync());
        Assert.Equal("Due", await ReasonsAsync(_analyst, file));
        await CodesAsync(StartAsync(_analyst, file, 3, "RequestedEarly", 400), "reason invalid");
        await StartAsync(_analyst, file, 3, "Due", 200);
        Assert.Equal("InReview 0", await QueueAsync());
        await CleanAsync();

        await SubmitAsync(_preparer, file, 4);
        // Submitted again: it is in "Decisions", and the date stays until the decision.
        Assert.Equal("", await QueueAsync());
        Assert.Equal(("Submitted", "2030-01-10"), await StateAsync(file));
        Assert.Equal([file], await WaitingAsync());
        await CleanAsync();
        await ProblemAsync(DecideAsync(_analyst, file, 5, "Approve", null, 403), "prepared_by_you");
        await DecideAsync(_worker, file, 5, "Approve", null, 200);
        Assert.Equal(("Approved", "2033-01-10"), await StateAsync(file));
        Assert.Equal("Later 1096", await QueueAsync());
        await CleanAsync();

        // The next round is started and submitted by others, and the first starter still cannot decide.
        await StartAsync(_reviewer, file, 6, "RequestedEarly", 200);
        await SubmitAsync(_preparer, file, 7);
        await ProblemAsync(DecideAsync(_analyst, file, 8, "Approve", null, 403), "prepared_by_you");
        await ProblemAsync(DecideAsync(_reviewer, file, 8, "Approve", null, 403), "prepared_by_you");
        await DecideAsync(_worker, file, 8, "Approve", null, 200);
        Assert.Equal(2, await Database.ScalarAsync<long>(_database, "SELECT count(DISTINCT risk_assessment_id) FROM file_reviews"));
        await CleanAsync();
    }

    [Fact]
    public async Task WholeRound_ChangeThatRaisesTheTier_OpensACaseAndNeedsAnotherReviewer()
    {
        var file = await ApprovedAsync();
        await StartAsync(_analyst, file, 3, "CircumstancesChanged", 200);
        var edited = AuditScene.Body(null, version: 4);
        edited["isPoliticallyExposed"] = true;
        var saved = await SendAsync(_preparer, HttpMethod.Put, $"{Files}/{file}", edited, 200);
        Assert.Equal(("InReview", "Simplified", "2030-01-10"), ((string?)saved["status"], (string?)saved["tier"], (string?)saved["nextReviewOn"]));
        await CleanAsync();

        await SubmitAsync(_preparer, file, 5);

        Assert.Equal("Enhanced", (string?)(await GetAsync($"{Files}/{file}"))["tier"]);
        await FinishAsync(file, "Unclear");
        await ProblemAsync(DecideAsync(Client(8, "Analyst"), file, 6, "Approve", null, 403), "needs_reviewer");
        await DecideAsync(_reviewer, file, 6, "Approve", null, 200, statement: true);
        Assert.Equal(("Approved", "2028-01-10"), await StateAsync(file));
        await CleanAsync();
    }

    [Fact]
    public async Task WholeRound_Rejected_IsFinalAndLeavesTheQueue()
    {
        var file = await ApprovedAsync();
        await StartAsync(_analyst, file, 3, "RequestedEarly", 200);
        await SubmitAsync(_preparer, file, 4);

        await DecideAsync(_reviewer, file, 5, "Reject", "RiskTooHigh", 200);

        Assert.Equal(("Rejected", null), await StateAsync(file));
        Assert.Equal("", await QueueAsync());
        await ProblemAsync(StartAsync(_analyst, file, 6, "RequestedEarly", 409), "not_approved");
        await ProblemAsync(SendAsync(_analyst, HttpMethod.Post, $"{Files}/{file}/submission", new { version = 6 }, 409), "not_a_draft");
        await CleanAsync();
    }

    /// <summary>A request for information gives no date, so it ends the one of the earlier approval, for the queue, the file and the check.</summary>
    [Fact]
    public async Task WholeRound_InformationRequestedInAReview_EndsTheDateUntilTheNextApproval()
    {
        var file = await ApprovedAsync();
        await StartAsync(_analyst, file, 3, "RequestedEarly", 200);
        await SubmitAsync(_preparer, file, 4);
        Assert.Equal(("Submitted", "2030-01-10"), await StateAsync(file));

        await DecideAsync(_reviewer, file, 5, "RequestInformation", "Identity", 200);
        Assert.Equal(("InformationRequested", null), await StateAsync(file));
        Assert.Equal("", await QueueAsync());
        Assert.Equal(new[] { file }, await IdsAsync($"{Files}?status=InformationRequested"));
        Assert.Null((await GetAsync($"{Files}/{file}/review-options"))["current"]);
        await CleanAsync();

        await SubmitAsync(_preparer, file, 6);
        Assert.Equal(("Submitted", null), await StateAsync(file));
        Assert.Equal([file], await WaitingAsync());
        await CleanAsync();

        _clock.Advance(TimeSpan.FromDays(1));
        await DecideAsync(_reviewer, file, 7, "Approve", null, 200);
        Assert.Equal(("Approved", "2030-01-11"), await StateAsync(file));
        Assert.Equal("Later 1096", await QueueAsync());
        await CleanAsync();
    }

    /// <summary>The next date is there only while nothing is due with the same name and tier.</summary>
    [Fact]
    public async Task Queue_NextDueOn_IsThereOnlyWhenNothingIsDue()
    {
        Assert.Equal("0 -", await NextAsync(""));
        var early = await ApprovedAsync();
        _clock.Advance(TimeSpan.FromDays(5));
        await ApprovedAsync();
        Assert.Equal("2 2030-01-10", await NextAsync(""));
        Assert.Equal("0 2030-01-10", await NextAsync("?status=Overdue"));
        Assert.Equal("0 -", await NextAsync("?tier=Enhanced"));

        _clock.SetUtcNow(new DateTimeOffset(2030, 1, 10, 0, 0, 0, TimeSpan.Zero));
        foreach (var query in new[] { "", "?status=Overdue", "?status=Later", "?tier=Simplified", "?order=NewestFirst" })
        {
            Assert.EndsWith(" -", await NextAsync(query), StringComparison.Ordinal);
        }

        await StartAsync(_analyst, early, 3, "Due", 200);
        Assert.Equal("2 2030-01-15", await NextAsync(""));

        async Task<string> NextAsync(string query)
        {
            var page = await GetAsync(Reviews + query);
            return $"{page["total"]} {(string?)page["nextDueOn"] ?? "-"}";
        }
    }

    [Theory]
    [InlineData(null, 401, 401)]
    [InlineData("", 200, 403)]
    [InlineData("Analyst", 200, 200)]
    [InlineData("Reviewer", 200, 200)]
    [InlineData("Admin", 200, 403)]
    [InlineData("Admin,Analyst", 200, 200)]
    public async Task Endpoints_EachRole_ReadOrStartAsAllowed(string? roles, int read, int start)
    {
        var file = await ApprovedAsync();
        using var client = roles is null ? _factory.CreateClient() : Client(9, roles.Split(',', StringSplitOptions.RemoveEmptyEntries));

        string[] answers =
        [
            (await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/review-options", null, read)).ToJsonString(),
            (await StartAsync(client, file, 3, "RequestedEarly", start)).ToJsonString(),
            (await SendAsync(client, HttpMethod.Get, Reviews, null, read)).ToJsonString(),
            (await SendAsync(client, HttpMethod.Post, $"{Reviews}/search", new { text = "zyx" }, read)).ToJsonString(),
            (await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/review-options", null, read)).ToJsonString(),
        ];

        // Never who did it.
        Assert.All(answers, answer => Assert.DoesNotContain("00000000-0000-4000-8000", answer, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Start_UnreadableOrUnknown_IsRefusedWithACode()
    {
        var file = await ApprovedAsync();

        await CodesAsync(SendAsync(_analyst, HttpMethod.Post, $"{Files}/{file}/reviews", new { }, 400), "version required,reason required");
        await CodesAsync(StartAsync(_analyst, file, 3, "requestedearly", 400), "reason invalid");
        await CodesAsync(StartAsync(_analyst, file, 3, "NewScreeningList", 400), "reason invalid");
        await ProblemAsync(StartAsync(_analyst, file, 2, "RequestedEarly", 409), "stale_version");
        await ProblemAsync(StartAsync(_analyst, Guid.CreateVersion7(), 3, "RequestedEarly", 404), "customer_file_not_found");
        await ProblemAsync(SendAsync(_guest, HttpMethod.Get, $"{Files}/{Guid.CreateVersion7()}/review-options", null, 404), "customer_file_not_found");
        Assert.Equal(0, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM file_reviews"));
        await CleanAsync();
    }

    [Fact]
    public async Task OptionsAndCommand_EveryFileUserAndReason_NeverDisagree()
    {
        var due = await ApprovedAsync();
        _clock.SetUtcNow(new DateTimeOffset(2030, 1, 10, 12, 0, 0, TimeSpan.Zero));
        var draft = await CreateAsync(SyntheticFile.Body(NewNumber()));
        var submitted = await CreateAsync(SyntheticFile.Body(NewNumber()));
        await SubmitAsync(_preparer, submitted, 1);
        var rejected = await CreateAsync(SyntheticFile.Body(NewNumber()));
        await SubmitAsync(_preparer, rejected, 1);
        await DecideAsync(_worker, rejected, 2, "Reject", "RiskTooHigh", 200);
        var inReview = await ApprovedAsync();
        await StartAsync(_analyst, inReview, 3, "RequestedEarly", 200);
        Guid[] files = [due, await ApprovedAsync(), draft, submitted, rejected, inReview];
        using var admin = Client(5, "Admin");
        var seen = new HashSet<string>();
        foreach (var file in files)
        {
            var version = (int)(await GetAsync($"{Files}/{file}"))["version"]!;
            foreach (var client in new[] { _preparer, _worker, _reviewer, admin, _guest })
            {
                var options = await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/review-options", null, 200);
                var refusal = (string?)options["refusal"];
                var possible = options["reasons"]!.AsArray().Select(reason => (string?)reason).ToList();
                Assert.Equal(refusal is null, possible.Count > 0);
                foreach (var reason in new[] { "Due", "CircumstancesChanged", "RequestedEarly", "NewScreeningList" })
                {
                    var answer = await AnswerAsync(client, file, new { version, reason });
                    seen.Add($"{refusal ?? "ok"} {answer}");
                    if (client == admin || client == _guest)
                    {
                        // The policy answers before the rule.
                        Assert.NotNull(refusal);
                        Assert.Equal("403 -", answer);
                        continue;
                    }

                    Assert.Equal(refusal is not null ? $"409 {refusal}" : possible.Contains(reason) ? "200 -" : "400 invalid_fields", answer);
                    if (answer == "200 -")
                    {
                        // As it was, for the next one. The trail keeps the entry, so there is no check at the end.
                        await Database.ExecuteAsync(_database, $"""
                            DELETE FROM file_reviews WHERE customer_file_id = '{file}';
                            UPDATE customer_files SET status = 'Approved', version = {version} WHERE id = '{file}'
                            """);
                    }
                }
            }
        }

        Assert.Equal(
            "not_approved 403 -,not_approved 409 not_approved,ok 200 -,ok 400 invalid_fields,read_only 403 -",
            string.Join(',', seen.Order(StringComparer.Ordinal)));
    }

    /// <summary>Only a reviewer hears it, and only when the file they see would need one.</summary>
    [Fact]
    public async Task Options_EnhancedOrConfirmedPep_SayThatAnotherReviewerIsNeeded()
    {
        var plain = await ApprovedAsync();
        var enhancedBody = SyntheticFile.Body(NewNumber());
        enhancedBody["isPoliticallyExposed"] = true;
        var enhanced = await WithCaseAsync(enhancedBody, "Unclear", hasStatement: null);
        var confirmed = await WithCaseAsync(AuditScene.Body(NewNumber()), "ConfirmedMatch", hasStatement: null);
        var unclear = await WithCaseAsync(AuditScene.Body(NewNumber()), "Unclear", hasStatement: true);
        Assert.Equal("Standard", (string?)(await GetAsync($"{Files}/{confirmed}"))["tier"]);

        foreach (var (file, expected) in new[] { (plain, false), (enhanced, true), (confirmed, true), (unclear, false) })
        {
            Assert.Equal((expected, false), (await LeavesAsync(_second, file), await LeavesAsync(_analyst, file)));
        }

        async Task<bool> LeavesAsync(HttpClient client, Guid file) => (bool)(await SendAsync(
            client, HttpMethod.Get, $"{Files}/{file}/review-options", null, 200))["leavesItToAnotherReviewer"]!;
        async Task<Guid> WithCaseAsync(JsonObject body, string finding, bool? hasStatement)
        {
            var file = await CreateAsync(body);
            await SubmitAsync(_preparer, file, 1);
            await FinishAsync(file, finding);
            await DecideAsync(_reviewer, file, 2, "Approve", null, 200, statement: hasStatement);
            return file;
        }
    }

    [Fact]
    public async Task Check_ReviewsChangedInTheDatabase_FindsEachChange()
    {
        var file = await ApprovedAsync();
        await StartAsync(_analyst, file, 3, "RequestedEarly", 200);
        await CleanAsync();

        const string reviews = "UPDATE file_reviews SET";
        await FindsAsync("review_changed,review_unmatched", $"{reviews} reason = 'CircumstancesChanged'", $"{reviews} reason = 'RequestedEarly'");
        await FindsAsync("review_changed,review_unmatched", $"{reviews} due_on = due_on + 1", $"{reviews} due_on = due_on - 1");
        await FindsAsync("review_changed,review_unmatched", $"{reviews} started_by = '{User(4)}'", $"{reviews} started_by = '{User(3)}'");
        await FindsAsync("review_changed,review_unmatched", $"{reviews} started_at = started_at + interval '1 day'", $"{reviews} started_at = started_at - interval '1 day'");
        await FindsAsync("unreadable_value", $"{reviews} reason = 'Zyxwina'", $"{reviews} reason = 'RequestedEarly'");
        await FindsAsync("file_state_differs", "UPDATE customer_files SET status = 'Approved'", "UPDATE customer_files SET status = 'InReview'");
        await FindsAsync("next_review_differs", "UPDATE customer_files SET next_review_on = NULL", "UPDATE customer_files SET next_review_on = '2030-01-10'");
        await Database.ExecuteAsync(_database, $"DELETE FROM customer_file_preparers WHERE user_id = '{User(3)}'");
        Assert.Equal("preparers_differ", await CodesOfCheckAsync());
        await Database.ExecuteAsync(_database, $"INSERT INTO customer_file_preparers (customer_file_id, user_id) VALUES ('{file}', '{User(3)}')");
        await CleanAsync();
        await Database.ExecuteAsync(_database, "DELETE FROM file_reviews");
        Assert.Equal("review_unmatched,file_state_differs", await CodesOfCheckAsync());

        async Task FindsAsync(string codes, string change, string undo)
        {
            await Database.ExecuteAsync(_database, change);
            Assert.Equal(codes, await CodesOfCheckAsync());
            await Database.ExecuteAsync(_database, undo);
            await CleanAsync();
        }

        async Task<string> CodesOfCheckAsync() =>
            string.Join(',', (await AuditCheck.ReportAsync(_factory.Services)).Failures.Select(failure => failure.Code));
    }

    private static string User(int number) => $"00000000-0000-4000-8000-0000000000{number + 0xc0:x2}";

    private HttpClient Client(int number, params string[] roles) => AuditScene.Client(_factory, User(number), roles);

    private string NewNumber() => $"ZZ{++_number:000000}";

    private static Task<JsonObject> SendAsync(HttpClient client, HttpMethod method, string path, object? body, int expected) =>
        AuditScene.SendAsync(client, method, path, body, expected);

    private Task<JsonObject> GetAsync(string path) => SendAsync(_guest, HttpMethod.Get, path, null, 200);

    private static Task<JsonObject> StartAsync(HttpClient client, Guid file, int version, string reason, int expected) =>
        SendAsync(client, HttpMethod.Post, $"{Files}/{file}/reviews", new { version, reason }, expected);

    private static Task<JsonObject> DecideAsync(
        HttpClient client, Guid file, int version, string kind, string? reason, int expected, bool? statement = null) =>
        SendAsync(client, HttpMethod.Post, $"{Files}/{file}/decisions", new { version, kind, reason, statement }, expected);

    private Task<JsonObject> SubmitAsync(HttpClient client, Guid file, int version)
    {
        // The newest assessment is the one with the highest id, which begins with the millisecond.
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        return SendAsync(client, HttpMethod.Post, $"{Files}/{file}/submission", new { version }, 200);
    }

    private async Task<Guid> CreateAsync(JsonObject body) => (Guid)(await SendAsync(_preparer, HttpMethod.Post, Files, body, 201))["id"]!;

    /// <summary>Simplified, so its date is three years after now. The worker decides.</summary>
    private async Task<Guid> ApprovedAsync()
    {
        var file = await CreateAsync(SyntheticFile.Body(NewNumber()));
        await SubmitAsync(_preparer, file, 1);
        await DecideAsync(_worker, file, 2, "Approve", null, 200);
        return file;
    }

    private async Task FinishAsync(Guid file, string finding)
    {
        var id = (Guid)(await GetAsync($"{Files}/{file}/case"))["id"]!;
        var path = $"{AuditScene.Cases}/{id}";
        await SendAsync(_worker, HttpMethod.Post, $"{path}/start", new { version = 1 }, 200);
        var hits = (await GetAsync(path))["hits"]!.AsArray();
        await SendAsync(_worker, HttpMethod.Post, $"{path}/findings", new
        {
            version = 2,
            findings = hits.Select(hit => new { reference = (string?)hit!["reference"], finding }),
        }, 200);
    }

    /// <summary>The status and the code of an answer.</summary>
    private async Task<string> AnswerAsync(HttpClient client, Guid file, object body)
    {
        using var response = await client.PostAsJsonAsync($"{Files}/{file}/reviews", body, _cancellationToken);
        var text = await response.Content.ReadAsStringAsync(_cancellationToken);
        return $"{(int)response.StatusCode} {(text.Length == 0 ? null : (string?)JsonNode.Parse(text)!["code"]) ?? "-"}";
    }

    private async Task<(string?, string?)> StateAsync(Guid file)
    {
        var details = await GetAsync($"{Files}/{file}");
        return ((string?)details["status"], (string?)details["nextReviewOn"]);
    }

    /// <summary>The status and the days of the only file of the queue. Exactly one filter must have it.</summary>
    private async Task<string> QueueAsync()
    {
        var all = (await GetAsync(Reviews))["items"]!.AsArray();
        var found = new List<string>();
        foreach (var status in new[] { "Overdue", "Within90Days", "Later", "InReview" })
        {
            var items = (await GetAsync($"{Reviews}?status={status}"))["items"]!.AsArray();
            Assert.All(items, item => Assert.Equal(status == "InReview", item!["startedAt"] is not null));
            found.AddRange(items.Select(item => $"{status} {item!["daysUntilDue"]}"));
        }

        Assert.Equal(all.Count, found.Count);
        return string.Join(',', found);
    }

    private static async Task<string> ReasonsAsync(HttpClient client, Guid file) => string.Join(',',
        (await SendAsync(client, HttpMethod.Get, $"{Files}/{file}/review-options", null, 200))["reasons"]!.AsArray().Select(reason => (string?)reason));

    private async Task<IEnumerable<Guid>> IdsAsync(string path) => (await GetAsync(path))["items"]!.AsArray().Select(item => (Guid)item!["id"]!);

    private Task<IEnumerable<Guid>> WaitingAsync() => IdsAsync("/api/v1/decisions");

    private async Task CleanAsync() => Assert.Empty(await AuditCheck.RunAsync(_factory.Services));

    private static async Task ProblemAsync(Task<JsonObject> answer, string code) => Assert.Equal(code, (string?)(await answer)["code"]);

    private static async Task CodesAsync(Task<JsonObject> answer, string expected) => Assert.Equal(
        expected, string.Join(',', (await answer)["errors"]!.AsArray().Select(error => $"{error!["field"]} {error["code"]}")));
}
