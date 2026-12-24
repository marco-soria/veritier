using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using VeriTier.Adapters.Persistence;
using VeriTier.Application.Screening;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// Approved files compared with a newer list through the api (ADR-0021). The source has three small editions of its own, and every
/// name is invented. Every test has its own database.
/// </summary>
public sealed class ComparisonTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Files = AuditScene.Files;
    private const string Reviews = "/api/v1/reviews";
    private const string Screening = Reviews + "/screening";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2027, 1, 10, 22, 30, 0, TimeSpan.Zero));
    private string _database = null!;
    private ApiFactory _factory = null!;
    private HttpClient _preparer = null!;
    private HttpClient _worker = null!;
    private HttpClient _analyst = null!;
    private HttpClient _reviewer = null!;
    private HttpClient _guest = null!;
    private HttpClient _admin = null!;
    private int _number;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CreateDatabaseAsync();
        _factory = new ApiFactory(_database, settings: new() { ["RateLimiting:SignedInPerMinute"] = "100000" })
        {
            ConfigureServices = services => services.AddSingleton<TimeProvider>(_clock)
                .Replace(ServiceDescriptor.Singleton<IScreeningListSource>(new SmallEditions())),
        };
        _preparer = Client(1, "Analyst");
        _worker = Client(2, "Analyst");
        _analyst = Client(3, "Analyst");
        _reviewer = Client(4, "Reviewer");
        _admin = Client(5, "Admin");
        _guest = Client(6);
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    /// <summary>The comparison and the start leave the tier and the date alone. Whoever compared it can decide, and the starter cannot.</summary>
    [Fact]
    public async Task WholeRound_NewHit_IsReviewedSubmittedAndDecidedByTheOneWhoComparedIt()
    {
        await PublishAsync("first");
        var file = await ApprovedAsync("Zorvan", "Quillmar");
        var before = await GetAsync($"{Files}/{file}");
        await PublishAsync("second");
        Assert.Equal("list 2, not compared 1, new hits 0", await StatusAsync());

        Assert.Equal("list 2, compared 1, new hits 1, left 0", await CompareAsync(_reviewer, 2));

        Assert.True(JsonNode.DeepEquals(before, await GetAsync($"{Files}/{file}")));
        Assert.Equal("list 2, not compared 0, new hits 1", await StatusAsync());
        Assert.Equal($"ApprovedFileScreened:CustomerFile:Approved:Approved:2:{User(4)}:32", await Database.ScalarAsync<string>(_database,
            "SELECT concat_ws(':', action, entity_type, state_before, state_after, list_version, actor_id, length(evidence_hash)) FROM audit_entries ORDER BY sequence DESC LIMIT 1"));
        var entry = (await SendAsync(_reviewer, HttpMethod.Get, $"{Files}/{file}/timeline", null, 200))["items"]!.AsArray()[^1]!;
        Assert.Equal(("ApprovedFileScreened", "You", 2), ((string?)entry["action"], (string?)entry["by"], (int)entry["listVersion"]!));
        var options = await SendAsync(_analyst, HttpMethod.Get, $"{Files}/{file}/review-options", null, 200);
        Assert.Equal("""["NewScreeningList"]""", options["reasons"]!.ToJsonString());
        var comparison = options["comparison"]!;
        Assert.Null(comparison["notComparedWith"]);
        Assert.Equal((2, _clock.GetUtcNow()), ((int)comparison["newest"]!["listNumber"]!, (DateTimeOffset)comparison["newest"]!["comparedAt"]!));
        var hit = Assert.Single(comparison["newest"]!["newHits"]!.AsArray())!;
        Assert.Equal(
            ("N-2", "Zorvan Quillmar", "NewEntry", "Weak", true),
            ((string?)hit["reference"], (string?)hit["name"], (string?)hit["novelty"], (string?)hit["strength"], (bool)hit["isMainName"]!));
        await CleanAsync();

        foreach (var reason in new[] { "Due", "RequestedEarly", "CircumstancesChanged" })
        {
            await InvalidReasonAsync(StartAsync(_analyst, file, 3, reason, 400));
        }

        var started = await StartAsync(_analyst, file, 3, "NewScreeningList", 200);
        Assert.Equal((string?)before["tier"], (string?)started["tier"]);
        Assert.Equal((string?)before["nextReviewOn"], (string?)started["nextReviewOn"]);
        Assert.Equal("list 2, not compared 0, new hits 0", await StatusAsync());
        Assert.Null((await GetAsync($"{Files}/{file}/review-options"))["comparison"]);
        await SubmitAsync(file, 4);
        await FinishAsync(file);
        Assert.Equal("prepared_by_you", (string?)(await DecideAsync(_analyst, file, 5, 403))["code"]);
        await DecideAsync(_reviewer, file, 5, 200, statement: true);

        // Approved with the active list, so there is nothing to compare.
        Assert.Equal("list 2, not compared 0, new hits 0", await StatusAsync());
        Assert.Equal("list 2, compared 0, new hits 0, left 0", await CompareAsync(_analyst, 2));
        await CleanAsync();
    }

    [Fact]
    public async Task Compare_KnownEntryThatChanged_IsNewWithItsStrength()
    {
        await PublishAsync("first");
        var file = await ApprovedAsync("Quiladran", "Wexustra", hasHit: true);
        await PublishAsync("second");

        Assert.Equal("list 2, compared 1, new hits 1, left 0", await CompareAsync(_analyst, 2));

        var hit = Assert.Single((await GetAsync($"{Files}/{file}/review-options"))["comparison"]!["newest"]!["newHits"]!.AsArray())!;
        Assert.Equal(("E-1", "ChangedEntry", "Strong"), ((string?)hit["reference"], (string?)hit["novelty"], (string?)hit["strength"]));
        await CleanAsync();
    }

    [Fact]
    public async Task Compare_FileWithoutNews_HasARecordAndKeepsItsReasons()
    {
        await PublishAsync("first");
        var file = await ApprovedAsync();
        Assert.Null((await GetAsync($"{Files}/{file}/review-options"))["comparison"]!["notComparedWith"]);
        await PublishAsync("second");
        var waiting = (await GetAsync($"{Files}/{file}/review-options"))["comparison"]!;
        Assert.Equal((2, true), ((int)waiting["notComparedWith"]!, waiting["newest"] is null));

        Assert.Equal("list 2, compared 1, new hits 0, left 0", await CompareAsync(_analyst, 2));

        var options = await SendAsync(_analyst, HttpMethod.Get, $"{Files}/{file}/review-options", null, 200);
        Assert.Equal((2, 0), ((int)options["comparison"]!["newest"]!["listNumber"]!, options["comparison"]!["newest"]!["newHits"]!.AsArray().Count));
        Assert.Equal("""["CircumstancesChanged","RequestedEarly"]""", options["reasons"]!.ToJsonString());
        await InvalidReasonAsync(StartAsync(_analyst, file, 3, "NewScreeningList", 400));
        Assert.Equal("1:0:0", await Database.ScalarAsync<string>(_database,
            "SELECT concat_ws(':', count(*), sum(new_hits), (SELECT count(*) FROM file_comparison_hits)) FROM file_comparisons"));
        await CleanAsync();
    }

    /// <summary>A submitted file is a decision that somebody still takes. Once approved with the earlier list it counts.</summary>
    [Fact]
    public async Task Compare_OnlyApprovedFiles_AndOneApprovedAfterThePublication()
    {
        await PublishAsync("first");
        var submitted = await CreateAsync("Zyxwina", "Testperson");
        await SubmitAsync(submitted, 1);
        await CreateAsync("Zyxwina", "Testperson");
        var inReview = await ApprovedAsync();
        await StartAsync(_analyst, inReview, 3, "RequestedEarly", 200);
        await PublishAsync("second");
        Assert.Equal("list 2, not compared 0, new hits 0", await StatusAsync());
        Assert.Equal("list 2, compared 0, new hits 0, left 0", await CompareAsync(_analyst, 2));

        await DecideAsync(_worker, submitted, 2, 200);

        Assert.Equal("list 2, not compared 1, new hits 0", await StatusAsync());
        Assert.Equal("list 2, compared 1, new hits 0, left 0", await CompareAsync(_analyst, 2));
        await CleanAsync();
    }

    /// <summary>The comparison is with the approval. A later one without new hits ends the alert, and one that still has them repeats it.</summary>
    [Fact]
    public async Task Compare_WithAThirdVersion_AlertsAgainOrEndsTheAlert()
    {
        await PublishAsync("first");
        var changed = await ApprovedAsync("Quiladran", "Wexustra", hasHit: true);
        var removed = await ApprovedAsync("Zorvan", "Quillmar");
        await PublishAsync("second");
        Assert.Equal("list 2, compared 2, new hits 2, left 0", await CompareAsync(_analyst, 2));
        Assert.Equal([(changed, 2), (removed, 2)], await AlertsAsync());

        await PublishAsync("third");
        // Until it is compared again, the alert of version 2 stays.
        Assert.Equal("list 3, not compared 2, new hits 2", await StatusAsync());
        Assert.Equal([(changed, 2), (removed, 2)], await AlertsAsync());
        Assert.Equal("list 3, compared 2, new hits 1, left 0", await CompareAsync(_analyst, 3));

        Assert.Equal("list 3, not compared 0, new hits 1", await StatusAsync());
        Assert.Equal([(changed, 3)], await AlertsAsync());
        Assert.Equal(4, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM file_comparisons"));
        await InvalidReasonAsync(StartAsync(_analyst, removed, 3, "NewScreeningList", 400));
        await StartAsync(_analyst, removed, 3, "RequestedEarly", 200);
        await StartAsync(_analyst, changed, 3, "NewScreeningList", 200);
        await CleanAsync();
    }

    /// <summary>The two filters are about different things, so one file can be in both.</summary>
    [Fact]
    public async Task Queue_DueFileWithNewHits_IsOverdueAndHasOnlyTheReasonOfTheList()
    {
        await PublishAsync("first");
        var file = await ApprovedAsync("Zorvan", "Quillmar");
        await ApprovedAsync();
        await PublishAsync("second");
        await CompareAsync(_analyst, 2);
        _clock.SetUtcNow(new DateTimeOffset(2030, 1, 10, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal([(file, 2)], await AlertsAsync());
        var overdue = (await GetAsync($"{Reviews}?status=Overdue"))["items"]!.AsArray();
        Assert.Equal([2, null], overdue.Select(item => (int?)item!["newHitsOnList"]).OrderDescending());
        var found = await SendAsync(_guest, HttpMethod.Post, $"{Reviews}/search", new { text = "zorvan", status = "NewHits", tier = "Simplified" }, 200);
        Assert.Equal((1, file), ((int)found["total"]!, (Guid)found["items"]![0]!["id"]!));
        var options = await SendAsync(_analyst, HttpMethod.Get, $"{Files}/{file}/review-options", null, 200);
        Assert.Equal("""["NewScreeningList"]""", options["reasons"]!.ToJsonString());
        await InvalidReasonAsync(StartAsync(_analyst, file, 3, "Due", 400));
    }

    /// <summary>The interrupted request keeps what it saved, and the next ones do the rest.</summary>
    [Fact]
    public async Task Compare_MoreFilesThanARequest_IsCompletedAlsoAfterAnInterruption()
    {
        await PublishAsync("first");
        await ApprovedAsync(60);
        await PublishAsync("second");
        var entries = await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM audit_entries");
        await Database.ExecuteAsync(_database, $"ALTER TABLE audit_entries ADD CONSTRAINT synthetic_failure CHECK (sequence <= {entries + 5})");

        await SendAsync(_analyst, HttpMethod.Post, Screening, new { listNumber = 2 }, 500);

        await Database.ExecuteAsync(_database, "ALTER TABLE audit_entries DROP CONSTRAINT synthetic_failure");
        Assert.Equal("list 2, not compared 55, new hits 0", await StatusAsync());
        await CleanAsync();
        Assert.Equal("list 2, compared 50, new hits 0, left 5", await CompareAsync(_analyst, 2));
        Assert.Equal("list 2, compared 5, new hits 0, left 0", await CompareAsync(_reviewer, 2));
        Assert.Equal("60:60", await RecordsAsync());
        await CleanAsync();
    }

    [Fact]
    public async Task Compare_TwoPeopleAtOnce_LeaveOneRecordAndOneEntryForEachFile()
    {
        await PublishAsync("first");
        await ApprovedAsync(20);
        await PublishAsync("second");

        var answers = await Database.RaceAsync(_database, UnitOfWork.AdvisoryLockKey,
            () => SendAsync(_analyst, HttpMethod.Post, Screening, new { listNumber = 2 }, 200),
            () => SendAsync(_reviewer, HttpMethod.Post, Screening, new { listNumber = 2 }, 200));

        Assert.Equal(20, answers.Sum(answer => (int)answer["compared"]!));
        Assert.Equal("20:20", await RecordsAsync());
        Assert.Equal("list 2, not compared 0, new hits 0", await StatusAsync());
        await CleanAsync();
    }

    /// <summary>Both read the file before either has the lock. The one that comes second asks the database again.</summary>
    [Theory]
    [InlineData("Zyxwina", "Testperson", "RequestedEarly")]
    [InlineData("Zorvan", "Quillmar", "RequestedEarly")]
    public async Task Race_ComparisonBeforeTheStart_RefusesTheReasonOfTheOldPage(string given, string family, string reason)
    {
        await PublishAsync("first");
        var file = await ApprovedAsync(given, family);
        await PublishAsync("second");

        var (compared, started) = await Database.InOrderAsync(_database, UnitOfWork.AdvisoryLockKey,
            () => SendAsync(_worker, HttpMethod.Post, Screening, new { listNumber = 2 }, 200),
            () => StartAsync(_analyst, file, 3, reason, 400));

        Assert.Equal(1, (int)compared["compared"]!);
        Assert.Equal("invalid_fields", (string?)started["code"]);
        Assert.Equal("""[{"field":"reason","code":"invalid"}]""", started["errors"]!.ToJsonString());
        Assert.Equal("Approved", (string?)(await GetAsync($"{Files}/{file}"))["status"]);
        Assert.Equal(0, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM file_reviews"));
        await CleanAsync();
        // What the page loads then works.
        var options = await SendAsync(_analyst, HttpMethod.Get, $"{Files}/{file}/review-options", null, 200);
        await StartAsync(_analyst, file, 3, (string)options["reasons"]!.AsArray()[^1]!, 200);
        await CleanAsync();
    }

    [Fact]
    public async Task Race_StartBeforeTheComparison_SkipsTheFileAndGoesOn()
    {
        await PublishAsync("first");
        var file = await ApprovedAsync();
        // Ids sort by creation, so the comparison comes to this one after the other.
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        await ApprovedAsync();
        await PublishAsync("second");

        var (_, compared) = await Database.InOrderAsync(_database, UnitOfWork.AdvisoryLockKey,
            () => StartAsync(_analyst, file, 3, "RequestedEarly", 200),
            () => SendAsync(_worker, HttpMethod.Post, Screening, new { listNumber = 2 }, 200));

        Assert.Equal((1, 0), ((int)compared["compared"]!, (int)compared["left"]!));
        Assert.Equal("InReview", (string?)(await GetAsync($"{Files}/{file}"))["status"]);
        Assert.Equal("1:1", await RecordsAsync());
        await CleanAsync();
    }

    [Theory]
    [InlineData(null, 401, 401)]
    [InlineData("", 200, 403)]
    [InlineData("Analyst", 200, 200)]
    [InlineData("Reviewer", 200, 200)]
    [InlineData("Admin", 200, 403)]
    public async Task Endpoints_EachRole_ReadOrCompareAsAllowed(string? roles, int read, int compare)
    {
        await PublishAsync("first");
        await ApprovedAsync("Zorvan", "Quillmar");
        await PublishAsync("second");
        using var client = roles is null ? _factory.CreateClient() : Client(9, roles.Split(',', StringSplitOptions.RemoveEmptyEntries));

        string[] answers =
        [
            (await SendAsync(client, HttpMethod.Get, Screening, null, read)).ToJsonString(),
            (await SendAsync(client, HttpMethod.Post, Screening, new { listNumber = 2 }, compare)).ToJsonString(),
        ];

        // Never who did it, and never a name.
        Assert.All(answers, answer => Assert.DoesNotContain("00000000-0000-4000-8000", answer, StringComparison.Ordinal));
        Assert.All(answers, answer => Assert.DoesNotContain("Quillmar", answer, StringComparison.Ordinal));
        Assert.Equal(compare == 200 ? 1 : 0, await Database.ScalarAsync<long>(_database, "SELECT count(*) FROM file_comparisons"));
    }

    [Fact]
    public async Task Compare_NoListAnotherListOrNoNumber_IsRefusedAndWritesNothing()
    {
        Assert.Equal((null, 0, 0), Numbers(await GetAsync(Screening)));
        Assert.Equal("no_screening_list", (string?)(await SendAsync(_analyst, HttpMethod.Post, Screening, new { listNumber = 1 }, 409))["code"]);
        await PublishAsync("first");
        await ApprovedAsync();
        await PublishAsync("second");

        foreach (var stale in new[] { 1, 3 })
        {
            Assert.Equal("list_changed", (string?)(await SendAsync(_analyst, HttpMethod.Post, Screening, new { listNumber = stale }, 409))["code"]);
        }

        var missing = await SendAsync(_analyst, HttpMethod.Post, Screening, new { }, 400);
        Assert.Equal("""[{"field":"listNumber","code":"required"}]""", missing["errors"]!.ToJsonString());
        Assert.Equal("0:0", await RecordsAsync());

        static (int?, int, int) Numbers(JsonObject status) =>
            ((int?)status["listNumber"], (int)status["notCompared"]!, (int)status["withNewHits"]!);
    }

    [Fact]
    public async Task Check_ComparisonsChangedInTheDatabase_FindsEachChange()
    {
        await PublishAsync("first");
        await ApprovedAsync("Zorvan", "Quillmar");
        await PublishAsync("second");
        await CompareAsync(_analyst, 2);
        await CleanAsync();

        const string both = "comparison_changed,comparison_unmatched";
        const string record = "UPDATE file_comparisons SET";
        const string hits = "UPDATE file_comparison_hits SET";
        await FindsAsync(both, $"{record} new_hits = 0", $"{record} new_hits = 1");
        await FindsAsync(both, $"{record} compared_by = '{User(4)}'", $"{record} compared_by = '{User(3)}'");
        await FindsAsync(both, $"{record} compared_at = compared_at + interval '1 day'", $"{record} compared_at = compared_at - interval '1 day'");
        await FindsAsync(both, $"{record} list_number = 3", $"{record} list_number = 2");
        await FindsAsync(both, $"{hits} novelty = 'Known'", $"{hits} novelty = 'NewEntry'");
        await FindsAsync(both, $"{hits} same_nationality = true", $"{hits} same_nationality = false");
        await FindsAsync(both, $"{hits} reference = 'N-3'", $"{hits} reference = 'N-2'");
        await FindsAsync("unreadable_value", $"{hits} novelty = 'Zyxwina'", $"{hits} novelty = 'NewEntry'");
        await Database.ExecuteAsync(_database, "DELETE FROM file_comparison_hits");
        Assert.Equal(both, await CodesOfCheckAsync());
        await Database.ExecuteAsync(_database, "DELETE FROM file_comparisons");
        Assert.Equal("comparison_unmatched", await CodesOfCheckAsync());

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

    private static Task<JsonObject> SendAsync(HttpClient client, HttpMethod method, string path, object? body, int expected) =>
        AuditScene.SendAsync(client, method, path, body, expected);

    private static Task<JsonObject> StartAsync(HttpClient client, Guid file, int version, string reason, int expected) =>
        SendAsync(client, HttpMethod.Post, $"{Files}/{file}/reviews", new { version, reason }, expected);

    private static Task<JsonObject> DecideAsync(HttpClient client, Guid file, int version, int expected, bool? statement = null) =>
        SendAsync(client, HttpMethod.Post, $"{Files}/{file}/decisions", new { version, kind = "Approve", statement }, expected);

    private static async Task InvalidReasonAsync(Task<JsonObject> answer) =>
        Assert.Equal("""[{"field":"reason","code":"invalid"}]""", (await answer)["errors"]!.ToJsonString());

    private HttpClient Client(int number, params string[] roles) => AuditScene.Client(_factory, User(number), roles);

    private Task<JsonObject> GetAsync(string path) => SendAsync(_guest, HttpMethod.Get, path, null, 200);

    private Task<JsonObject> PublishAsync(string edition) => SendAsync(_admin, HttpMethod.Post, "/api/v1/screening-lists", new { edition }, 201);

    private async Task<string> StatusAsync()
    {
        var status = await GetAsync(Screening);
        return $"list {status["listNumber"]}, not compared {status["notCompared"]}, new hits {status["withNewHits"]}";
    }

    private static async Task<string> CompareAsync(HttpClient client, int listNumber)
    {
        var answer = await SendAsync(client, HttpMethod.Post, Screening, new { listNumber }, 200);
        return $"list {answer["listNumber"]}, compared {answer["compared"]}, new hits {answer["withNewHits"]}, left {answer["left"]}";
    }

    /// <summary>The files of the filter with their list version, by creation.</summary>
    private async Task<IEnumerable<(Guid, int)>> AlertsAsync() => (await GetAsync($"{Reviews}?status=NewHits"))["items"]!.AsArray()
        .Select(item => ((Guid)item!["id"]!, (int)item["newHitsOnList"]!)).OrderBy(item => item.Item1.ToString(), StringComparer.Ordinal);

    private Task<string> RecordsAsync() => Database.ScalarAsync<string>(_database, """
        SELECT concat_ws(':', (SELECT count(*) FROM file_comparisons), (SELECT count(*) FROM audit_entries WHERE action = 'ApprovedFileScreened'))
        """);

    private async Task<Guid> CreateAsync(string given, string family)
    {
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        var body = SyntheticFile.Body($"ZZ{++_number:000000}", givenName: given);
        body["familyName"] = family;
        return (Guid)(await SendAsync(_preparer, HttpMethod.Post, Files, body, 201))["id"]!;
    }

    private Task<JsonObject> SubmitAsync(Guid file, int version)
    {
        // The newest assessment is the one with the highest id, which begins with the millisecond.
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        return SendAsync(_preparer, HttpMethod.Post, $"{Files}/{file}/submission", new { version }, 200);
    }

    private async Task<Guid> ApprovedAsync(string given = "Zyxwina", string family = "Testperson", bool hasHit = false)
    {
        var file = await CreateAsync(given, family);
        await SubmitAsync(file, 1);
        if (hasHit)
        {
            await FinishAsync(file);
        }

        await DecideAsync(_reviewer, file, 2, 200, statement: hasHit ? true : null);
        return file;
    }

    private async Task ApprovedAsync(int count)
    {
        for (var index = 0; index < count; index++)
        {
            await ApprovedAsync();
        }
    }

    private async Task FinishAsync(Guid file)
    {
        var path = $"{AuditScene.Cases}/{(await GetAsync($"{Files}/{file}/case"))["id"]}";
        await SendAsync(_worker, HttpMethod.Post, $"{path}/start", new { version = 1 }, 200);
        var hits = (await GetAsync(path))["hits"]!.AsArray();
        await SendAsync(_worker, HttpMethod.Post, $"{path}/findings", new
        {
            version = 2,
            findings = hits.Select(hit => new { reference = (string?)hit!["reference"], finding = "Unclear" }),
        }, 200);
    }

    private async Task CleanAsync() => Assert.Empty(await AuditCheck.RunAsync(_factory.Services));

    /// <summary>From the first to the second: E-1 gains a nationality and N-2 is new. The third has no N-2 any more.</summary>
    private sealed class SmallEditions : IScreeningListSource
    {
        public Task<IReadOnlyList<SourceEdition>> GetEditionsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SourceEdition>>(
            [
                Edition("first", Entry("E-1", "Quiladran Wexustra"), Entry("X-9", "Belmira Tostrevo")),
                Edition("second", Entry("E-1", "Quiladran Wexustra", "PE"), Entry("N-2", "Zorvan Quillmar"), Entry("X-9", "Belmira Tostrevo")),
                Edition("third", Entry("E-1", "Quiladran Wexustra", "PE"), Entry("X-9", "Belmira Tostrevo")),
            ]);

        private static SourceEdition Edition(string name, params SourceEntry[] entries) =>
            new() { Edition = name, Date = new DateOnly(2027, 1, 1), Entries = entries };

        private static SourceEntry Entry(string reference, string name, params string[] nationalities) => new()
        {
            Reference = reference,
            Kind = "Sanctions",
            Name = name,
            OtherNames = [],
            DateOfBirth = "1950-01-01",
            Nationalities = nationalities,
        };
    }
}
