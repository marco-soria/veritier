using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using VeriTier.Application.Screening;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// The api on a database of its own, with a clock that the test moves and two small invented editions. Quiladran Wexustra is a
/// strong hit on both, and the second one has another entry with that name.
/// </summary>
internal sealed class RetentionWorld : IAsyncDisposable
{
    public const string Files = AuditScene.Files;

    private int _number;

    public RetentionWorld(string database, Action<IServiceCollection>? configure = null)
    {
        Database = database;
        Factory = new ApiFactory(database, settings: new() { ["RateLimiting:SignedInPerMinute"] = "100000" })
        {
            ConfigureServices = services =>
            {
                services.AddSingleton<TimeProvider>(Clock)
                    .Replace(ServiceDescriptor.Singleton<IScreeningListSource>(new SmallEditions()));
                configure?.Invoke(services);
            },
        };
        Preparer = Client(1, "Analyst");
        Worker = Client(2, "Analyst");
        Analyst = Client(3, "Analyst");
        Reviewer = Client(4, "Reviewer");
        Admin = Client(5, "Admin");
        SecondAdmin = Client(8, "Admin");
        Guest = Client(6);
    }

    public string Database { get; }

    /// <summary>Starts two months ago at 22:30: PostgreSQL has the real time, and an erasure must not come after its cleanup.</summary>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-60).AddHours(22.5), TimeSpan.Zero));

    public ApiFactory Factory { get; }

    public HttpClient Preparer { get; }

    public HttpClient Worker { get; }

    public HttpClient Analyst { get; }

    public HttpClient Reviewer { get; }

    public HttpClient Admin { get; }

    public HttpClient SecondAdmin { get; }

    public HttpClient Guest { get; }

    public ValueTask DisposeAsync() => Factory.DisposeAsync();

    public static string User(int number) => $"00000000-0000-4000-8000-0000000000{number + 0xc0:x2}";

    public HttpClient Client(int number, params string[] roles) => AuditScene.Client(Factory, User(number), roles);

    public Task<JsonObject> GetAsync(string path) => AuditScene.SendAsync(Guest, HttpMethod.Get, path, null, 200);

    public Task<JsonObject> FileAsync(Guid file) => GetAsync($"{Files}/{file}");

    public static Task<JsonObject> PostAsync(HttpClient client, string path, object? body, int expected = 200) =>
        AuditScene.SendAsync(client, HttpMethod.Post, path, body, expected);

    public async Task PublishAsync(string edition)
    {
        Clock.Advance(TimeSpan.FromMilliseconds(1));
        await PostAsync(Admin, "/api/v1/screening-lists", new { edition }, 201);
    }

    public static Task<JsonObject> CloseAsync(HttpClient client, Guid file, int version, string reason = "CustomerRequest", int expected = 200) =>
        PostAsync(client, $"{Files}/{file}/closure", new { version, reason }, expected);

    public Task<JsonObject> DecideAsync(Guid file, int version, string kind, string? reason = null, bool? statement = null, int expected = 200) =>
        PostAsync(Reviewer, $"{Files}/{file}/decisions", new { version, kind, reason, statement }, expected);

    public Task<JsonObject> StartReviewAsync(Guid file, int version, string reason = "RequestedEarly", int expected = 200) =>
        PostAsync(Analyst, $"{Files}/{file}/reviews", new { version, reason }, expected);

    /// <summary>Draft, version 1.</summary>
    public async Task<Guid> CreateAsync(string given = "Zyxwina", string family = "Testperson", string? number = null)
    {
        Clock.Advance(TimeSpan.FromMilliseconds(1));
        var body = SyntheticFile.Body(number ?? $"ZZ{++_number:00000}K", givenName: given);
        body["familyName"] = family;
        if (family == "Testperson")
        {
            // Another day than the person with hits, so that a search for that day finds only them.
            body["dateOfBirth"] = "1971-05-06";
        }

        return (Guid)(await PostAsync(Preparer, Files, body, 201))["id"]!;
    }

    /// <summary>The newest assessment is the one with the highest id, which begins with the millisecond.</summary>
    public Task<JsonObject> SubmitAsync(Guid file, int version)
    {
        Clock.Advance(TimeSpan.FromMilliseconds(1));
        return PostAsync(Preparer, $"{Files}/{file}/submission", new { version });
    }

    /// <summary>A file without a hit in one of the states that a command leads to.</summary>
    public async Task<(Guid Id, int Version)> InStateAsync(string status)
    {
        var file = await CreateAsync();
        if (status == "Draft")
        {
            return (file, 1);
        }

        await SubmitAsync(file, 1);
        switch (status)
        {
            case "Submitted": return (file, 2);
            case "Rejected": await DecideAsync(file, 2, "Reject", "RiskTooHigh"); return (file, 3);
            case "InformationRequested": await DecideAsync(file, 2, "RequestInformation", "Identity"); return (file, 3);
            default: await DecideAsync(file, 2, "Approve"); break;
        }

        switch (status)
        {
            case "Approved": return (file, 3);
            case "InReview": await StartReviewAsync(file, 3); return (file, 4);
            case "Closed": await CloseAsync(Analyst, file, 3); return (file, 4);
            default: throw new ArgumentOutOfRangeException(nameof(status));
        }
    }

    /// <summary>With a strong hit, a finished case and an approval. Version 3.</summary>
    public async Task<Guid> ApprovedWithHitAsync(string? number = null)
    {
        var file = await CreateAsync("Quiladran", "Wexustra", number);
        await SubmitAsync(file, 1);
        await FinishCaseAsync(file);
        await DecideAsync(file, 2, "Approve", statement: true);
        return file;
    }

    public async Task<Guid> FinishCaseAsync(Guid file)
    {
        var id = (Guid)(await GetAsync($"{Files}/{file}/case"))["id"]!;
        var path = $"{AuditScene.Cases}/{id}";
        await PostAsync(Worker, $"{path}/start", new { version = 1 });
        var hits = (await GetAsync(path))["hits"]!.AsArray();
        await PostAsync(Worker, $"{path}/findings", new
        {
            version = 2,
            findings = hits.Select(hit => new { reference = (string?)hit!["reference"], finding = "Unclear" }),
        });
        return id;
    }

    public async Task CleanAsync() => Assert.Empty(await AuditCheck.RunAsync(Factory.Services));

    public async Task<string> CodesAsync() =>
        string.Join(',', (await AuditCheck.ReportAsync(Factory.Services)).Failures.Select(failure => failure.Code));

    private sealed class SmallEditions : IScreeningListSource
    {
        public Task<IReadOnlyList<SourceEdition>> GetEditionsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SourceEdition>>(
            [
                Edition("first", Entry("K-7731", "Quiladran Wexustra")),
                Edition("second", Entry("K-7731", "Quiladran Wexustra"), Entry("N-4452", "Quiladran Wexustra")),
            ]);

        private static SourceEdition Edition(string name, params SourceEntry[] entries) =>
            new() { Edition = name, Date = new DateOnly(2027, 1, 1), Entries = entries };

        private static SourceEntry Entry(string reference, string name) => new()
        {
            Reference = reference,
            Kind = "Sanctions",
            Name = name,
            OtherNames = [],
            DateOfBirth = "1990-02-03",
            Nationalities = ["PE"],
        };
    }
}
