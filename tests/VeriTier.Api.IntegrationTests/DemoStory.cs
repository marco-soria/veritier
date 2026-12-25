using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using VeriTier.Adapters.DemoData;
using VeriTier.Application.Screening;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// The story of <c>scripts/demo.ps1</c>, with the real editions and through the use cases. It has dates of the past, which ADR-0015
/// allows only here: a database that is thrown away. No development identity did anything in it, so each can play any part.
/// </summary>
internal sealed class DemoStory : IAsyncDisposable
{
    public const string FirstEdition = "2026-12";
    public const string SecondEdition = "2026-12-24";

    /// <summary>Without a hit on the first edition, and with a new entry on the second one.</summary>
    public const string WithNewEntry = "Blorihask Jaskihask";

    /// <summary>With a weak hit on the first edition. The second one changed that entry.</summary>
    public const string WithChangedEntry = "Grenumedran Zorurix";

    private const string Files = AuditScene.Files;
    private const int OtherApproved = 10;

    private readonly FakeTimeProvider _clock =
        new(new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-60).AddHours(15), TimeSpan.Zero))
        {
            // Every file gets a time of its own, so the lists have the same order each time.
            AutoAdvanceAmount = TimeSpan.FromSeconds(1),
        };

    private readonly HttpClient _worker;
    private readonly HttpClient _analyst;
    private readonly HttpClient _reviewer;
    private readonly HttpClient _admin;

    public DemoStory(string database)
    {
        Factory = new ApiFactory(database, settings: new()
        {
            ["RateLimiting:SignedInPerMinute"] = "100000",
            // The api of the demo runs in Development, and has to know the documents of these files.
            ["DocumentHash:Key"] = DevelopmentKey(),
        })
        {
            ConfigureServices = services => services.AddSingleton<TimeProvider>(_clock),
        };
        _worker = Client(2, "Analyst");
        _analyst = Client(3, "Analyst");
        _reviewer = Client(4, "Reviewer");
        _admin = Client(5, "Admin");
    }

    public ApiFactory Factory { get; }

    public ValueTask DisposeAsync() => Factory.DisposeAsync();

    public async Task WriteAsync()
    {
        await PublishAsync(FirstEdition);
        await using (var output = new StringWriter())
        {
            Assert.True(await SeedCommand.RunAsync(Factory.Services, dryRun: false, output) == 0, output.ToString());
        }

        _clock.Advance(TimeSpan.FromDays(1));
        // The last ones first: they are at the top of the list, which then shows several states.
        var customers = (await CustomersAsync()).Where(customer => customer.IsSubmitted).Reverse().ToArray();
        var closed = customers.First(customer => customer.Group == DemoGroup.PlantedOnlyTheName && NameOf(customer) != WithChangedEntry);
        await ApproveAsync(closed);
        await RetentionWorld.CloseAsync(_analyst, await IdOfAsync(closed), 3);
        foreach (var name in new[] { WithNewEntry, WithChangedEntry })
        {
            await ApproveAsync(customers.Single(customer => NameOf(customer) == name));
        }

        foreach (var customer in customers.Where(customer => customer.Group == DemoGroup.Clean && NameOf(customer) != WithNewEntry).Take(OtherApproved))
        {
            await ApproveAsync(customer);
        }

        // Just before now: the api of the demo and PostgreSQL have the real time.
        _clock.SetUtcNow(DateTimeOffset.UtcNow.AddMinutes(-1));
        await PublishAsync(SecondEdition);
    }

    public HttpClient Client(int number, params string[] roles) => AuditScene.Client(Factory, RetentionWorld.User(number), roles);

    public Task PublishAsync(string edition) =>
        RetentionWorld.PostAsync(_admin, "/api/v1/screening-lists", new { edition }, 201);

    private static string NameOf(DemoCustomer customer) => $"{customer.Input.GivenName} {customer.Input.FamilyName}";

    private static string DevelopmentKey()
    {
        using var settings = JsonDocument.Parse(
            File.ReadAllText(Repository.PathOf("src", "backend", "VeriTier.Api", "appsettings.Development.json")));
        return settings.RootElement.GetProperty("DocumentHash").GetProperty("Key").GetString()!;
    }

    private async Task<IReadOnlyList<DemoCustomer>> CustomersAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<IScreeningListQueries>();
        var list = Assert.Single(await queries.ListAsync(TestContext.Current.CancellationToken));
        return DemoCustomers.Create(await queries.ListEntriesAsync(list.Id, null, int.MaxValue, TestContext.Current.CancellationToken));
    }

    private async Task<Guid> IdOfAsync(DemoCustomer customer)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var found = await ActivatorUtilities.CreateInstance<DemoUseCases>(scope.ServiceProvider)
            .Find.ExecuteAsync(customer.Input, TestContext.Current.CancellationToken);
        return found.Value!.Value;
    }

    /// <summary>Somebody finishes the case, if there is one, and somebody else approves the file.</summary>
    private async Task ApproveAsync(DemoCustomer customer)
    {
        var file = await IdOfAsync(customer);
        bool? statement = null;
        using (var response = await _worker.GetAsync($"{Files}/{file}/case", TestContext.Current.CancellationToken))
        {
            // Many points open a case too, without a hit.
            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                statement = await FinishCaseAsync(response) ? true : null;
            }
        }

        await RetentionWorld.PostAsync(_reviewer, $"{Files}/{file}/decisions", new { version = 2, kind = "Approve", statement });
    }

    /// <returns>Whether it has hits. An unclear one needs a statement before an approval.</returns>
    private async Task<bool> FinishCaseAsync(HttpResponseMessage response)
    {
        var reviewCase = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken);
        var path = $"{AuditScene.Cases}/{reviewCase!["id"]}";
        await RetentionWorld.PostAsync(_worker, $"{path}/start", new { version = 1 });
        var hits = (await AuditScene.SendAsync(_worker, HttpMethod.Get, path, null, 200))["hits"]!.AsArray();
        var findings = hits.Select(hit => new { reference = (string?)hit!["reference"], finding = "Unclear" });
        await RetentionWorld.PostAsync(_worker, $"{path}/findings", new { version = 2, findings });
        return hits.Count > 0;
    }
}
