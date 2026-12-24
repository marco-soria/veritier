using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using VeriTier.Adapters.Persistence;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Api.IntegrationTests;

/// <summary>What every read and every command does with a file that was closed or erased (ADR-0022).</summary>
public sealed class ErasedFileTests(AuditScene scene) : IClassFixture<AuditScene>
{
    private const string Data =
        "given_name, family_name, date_of_birth, nationality, country_of_residence, document_type, document_issuing_country, "
        + "document_fingerprint, document_last4, occupation, expected_monthly_volume_usd, source_of_funds, is_politically_exposed";

    private static readonly string[] _personal =
    [
        "givenName", "familyName", "dateOfBirth", "nationality", "countryOfResidence", "documentType", "documentIssuingCountry",
        "documentLast4", "occupation", "expectedMonthlyVolumeUsd", "sourceOfFunds", "isPoliticallyExposed", "tier", "points", "nextReviewOn",
    ];

    [Fact]
    public async Task ClosedFile_ReadEverywhere_IsShownWithoutValuesInItsCases()
    {
        await using var factory = new ApiFactory(await ClosedAsync());
        using var client = Client(factory);

        var file = await GetAsync(client, FilePath);
        Assert.Equal(("Closed", "Quiladran", "Standard"), ((string?)file["status"], (string?)file["givenName"], (string?)file["tier"]));
        Assert.Equal([$"{scene.Waiting}:Submitted", $"{scene.Twice}:Closed"], await ItemsAsync(client, AuditScene.Files, "status"));
        Assert.Equal([$"{scene.Twice}:Closed"], await FoundAsync(client, "Quiladran"));
        Assert.Equal([$"{scene.FirstCase}:Closed", $"{scene.SecondCase}:Closed"], await ItemsAsync(client, AuditScene.Cases, "fileStatus"));

        // Closed from any state, so the values may not be the ones that were compared (ADR-0017).
        foreach (var id in new[] { scene.FirstCase, scene.SecondCase })
        {
            var details = await GetAsync(client, $"{AuditScene.Cases}/{id}");
            Assert.Null(details["customer"]);
            Assert.NotEmpty(details["hits"]!.AsArray());
            Assert.DoesNotContain("1990-02-03", details.ToJsonString(), StringComparison.Ordinal);
        }

        await AssertInNoQueueAsync(client);
        Assert.Equal(2, (await GetAsync(client, $"{FilePath}/decisions"))["items"]!.AsArray().Count);
        Assert.Equal(13, (await GetAsync(client, $"{FilePath}/timeline"))["items"]!.AsArray().Count);
        await GetAsync(client, $"{FilePath}/assessment");
        await GetAsync(client, $"{FilePath}/case");
    }

    [Fact]
    public async Task ErasedFile_ReadEverywhere_HasNoValuesAndNoCases()
    {
        await using var factory = new ApiFactory(await ErasedAsync());
        using var client = Client(factory);

        var file = await GetAsync(client, FilePath);
        Assert.Equal("Erased", (string?)file["status"]);
        Assert.All(_personal, field => Assert.True(file.ContainsKey(field) && file[field] is null, field));
        var items = (await GetAsync(client, AuditScene.Files))["items"]!.AsArray();
        Assert.Equal([$"{scene.Waiting}:Submitted", $"{scene.Twice}:Erased"], items.Select(item => $"{item!["id"]}:{item["status"]}"));
        Assert.All(["givenName", "familyName", "tier", "points"], field => Assert.Null(items[1]![field]));

        Assert.Empty(await FoundAsync(client, "Quiladran"));
        Assert.Empty(await FoundAsync(client, "null"));
        Assert.Equal([$"{scene.Waiting}:Submitted"], await FoundAsync(client, "Zyxwina"));
        Assert.Empty(await ItemsAsync(client, AuditScene.Cases, "fileStatus"));
        foreach (var path in new[]
        {
            $"{AuditScene.Cases}/{scene.FirstCase}", $"{AuditScene.Cases}/{scene.SecondCase}", $"{FilePath}/case", $"{FilePath}/assessment",
        })
        {
            await AuditScene.SendAsync(client, HttpMethod.Get, path, null, 404);
        }

        await AssertInNoQueueAsync(client);
        Assert.Empty((await GetAsync(client, $"{FilePath}/decisions"))["items"]!.AsArray());
        // Also the entries of its cases, whose ids are in the record of the erasure.
        Assert.Equal(14, (await GetAsync(client, $"{FilePath}/timeline"))["items"]!.AsArray().Count);
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Erased")]
    public async Task FinalFile_EveryCommand_IsRefusedAndOthersGoOn(string state)
    {
        var database = state == "Closed" ? await ClosedAsync() : await ErasedAsync();
        await using var factory = new ApiFactory(database);
        using var client = Client(factory);
        var before = await GetAsync(client, FilePath);
        var version = (int)before["version"]!;
        var entries = await Database.ScalarAsync<long>(database, "SELECT count(*) FROM audit_entries");

        foreach (var (method, path, body, code) in new (HttpMethod, string, object, string)[]
        {
            (HttpMethod.Put, FilePath, AuditScene.Body(null, version), "not_a_draft"),
            (HttpMethod.Put, FilePath, AuditScene.Body(AuditScene.Number, version), "not_a_draft"),
            (HttpMethod.Post, $"{FilePath}/submission", new { version }, "not_a_draft"),
            (HttpMethod.Post, $"{FilePath}/decisions", new { version, kind = "Approve" }, "not_submitted"),
            (HttpMethod.Post, $"{FilePath}/reviews", new { version, reason = "RequestedEarly" }, "not_approved"),
            (HttpMethod.Post, $"{FilePath}/closure", new { version, reason = "NoAnswer" }, "not_closable"),
            (HttpMethod.Post, $"{FilePath}/erasure", new { version }, "not_erasable"),
        })
        {
            Assert.Equal(code, (string?)(await AuditScene.SendAsync(client, method, path, body, 409))["code"]);
        }

        await AuditScene.SendAsync(
            client, HttpMethod.Post, $"{AuditScene.Cases}/{scene.SecondCase}/start", new { version = 3 }, state == "Closed" ? 409 : 404);
        var compared = await AuditScene.SendAsync(client, HttpMethod.Post, "/api/v1/reviews/screening", new { listNumber = 1 }, 200);
        Assert.Equal((0, 0), ((int)compared["compared"]!, (int)compared["left"]!));
        Assert.True(JsonNode.DeepEquals(before, await GetAsync(client, FilePath)));
        Assert.Equal(entries, await Database.ScalarAsync<long>(database, "SELECT count(*) FROM audit_entries"));

        // Another file, and the check.
        var other = (string?)(await AuditScene.SendAsync(client, HttpMethod.Post, AuditScene.Files, SyntheticFile.Body("ZZ000003"), 201))["id"];
        await AuditScene.SendAsync(client, HttpMethod.Post, $"{AuditScene.Files}/{other}/submission", new { version = 1 }, 200);
        Assert.Empty(await AuditCheck.RunAsync(factory.Services));
        var duplicate = await AuditScene.SendAsync(
            client, HttpMethod.Post, AuditScene.Files, SyntheticFile.Body(AuditScene.Number), state == "Closed" ? 409 : 201);
        Assert.Equal(state == "Closed" ? "duplicate_document" : null, (string?)duplicate["code"]);
    }

    [Fact]
    public async Task ErasedFile_LoadedAsAggregate_ThrowsWithoutAValueWhenItsDataIsRead()
    {
        await using var factory = new ApiFactory(await ErasedAsync());
        await using var scope = factory.Services.CreateAsyncScope();
        var file = await scope.ServiceProvider.GetRequiredService<VeriTierDbContext>().CustomerFiles
            .SingleAsync(item => item.Id == scene.Twice, TestContext.Current.CancellationToken);

        Assert.Equal((CustomerFileStatus.Erased, false), (file.Status, file.IsEditable));
        foreach (var read in new Func<object>[] { () => file.Person, () => file.Document, () => file.Risk })
        {
            Assert.Equal("The customer file has no data: it was erased.", Assert.Throws<InvalidOperationException>(read).Message);
        }
    }

    public static TheoryData<string> Columns => [.. Data.Split(", ")];

    [Theory]
    [MemberData(nameof(Columns))]
    public async Task Database_FileWithoutOneValue_IsRefused(string column) =>
        await AssertRefusedAsync(await scene.CopyAsync(), $"UPDATE customer_files SET {column} = NULL WHERE id = '{scene.Waiting}'");

    [Theory]
    [InlineData("given_name = 'Synthetic'")]
    [InlineData("is_politically_exposed = false")]
    [InlineData("tier = 'Standard'")]
    [InlineData("points = 0")]
    [InlineData("next_review_on = '2027-01-01'")]
    [InlineData("status = 'Rejected'")]
    public async Task Database_ErasedFileWithAValueOrAnotherState_IsRefused(string change) =>
        await AssertRefusedAsync(await ErasedAsync(), $"UPDATE customer_files SET {change} WHERE id = '{scene.Twice}'");

    private string FilePath => $"{AuditScene.Files}/{scene.Twice}";

    private static HttpClient Client(ApiFactory factory) =>
        AuditScene.Client(factory, AuditScene.Guest, "Analyst", "Reviewer", "Admin");

    private async Task<string> ClosedAsync()
    {
        var database = await scene.CopyAsync();
        await using var factory = new ApiFactory(database);
        using var worker = AuditScene.Client(factory, AuditScene.Worker, "Analyst");
        await AuditScene.SendAsync(worker, HttpMethod.Post, $"{FilePath}/closure", new { version = 6, reason = "CustomerRequest" }, 200);
        return database;
    }

    /// <summary>By the real command, eight days after the end of the relationship.</summary>
    private async Task<string> ErasedAsync()
    {
        var database = await ClosedAsync();
        await using var factory = new ApiFactory(database)
        {
            ConfigureServices = services => services.AddSingleton<TimeProvider>(new FakeTimeProvider(DateTimeOffset.UtcNow.AddDays(8))),
        };
        using var admin = AuditScene.Client(factory, AuditScene.Guest, "Admin");
        var answer = await AuditScene.SendAsync(admin, HttpMethod.Post, "/api/v1/retention/erasures", new { }, 200);
        Assert.Equal((1, 0, 0), ((int)answer["erased"]!, answer["refused"]!.AsArray().Count, (int)answer["left"]!));
        return database;
    }

    private static async Task AssertRefusedAsync(string database, string sql)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(() => Database.ExecuteAsync(database, sql));
        Assert.Equal((PostgresErrorCodes.CheckViolation, "ck_customer_files_whole_or_erased"), (exception.SqlState, exception.ConstraintName));
    }

    private async Task AssertInNoQueueAsync(HttpClient client)
    {
        foreach (var path in new[]
        {
            "/api/v1/decisions?state=Approved", "/api/v1/decisions?state=Rejected", "/api/v1/decisions?state=InformationRequested", "/api/v1/reviews",
        })
        {
            Assert.Empty((await GetAsync(client, path))["items"]!.AsArray());
        }

        Assert.Equal($"{scene.Waiting}", (string?)Assert.Single((await GetAsync(client, "/api/v1/decisions"))["items"]!.AsArray())!["id"]);
        Assert.All(
            (await GetAsync(client, $"{FilePath}/decision-options"))["options"]!.AsArray(),
            option => Assert.Equal("not_submitted", (string?)option!["refusal"]));
        Assert.Equal("not_approved", (string?)(await GetAsync(client, $"{FilePath}/review-options"))["refusal"]);
    }

    private static Task<JsonObject> GetAsync(HttpClient client, string path) =>
        AuditScene.SendAsync(client, HttpMethod.Get, path, null, 200);

    private static async Task<IEnumerable<string>> ItemsAsync(HttpClient client, string path, string field) =>
        (await GetAsync(client, path))["items"]!.AsArray().Select(item => $"{item!["id"]}:{item[field]}");

    private static async Task<IEnumerable<string>> FoundAsync(HttpClient client, string text) =>
        (await AuditScene.SendAsync(client, HttpMethod.Post, $"{AuditScene.Files}/search", new { text }, 200))["items"]!.AsArray()
            .Select(item => $"{item!["id"]}:{item["status"]}");
}
