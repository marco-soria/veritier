using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using VeriTier.Adapters.Persistence;
using VeriTier.Application.Audit;
using VeriTier.Domain.Audit;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// A database with a file that was submitted twice and approved (<see cref="Twice"/>) and one that waits (<see cref="Waiting"/>).
/// The entries: 1 the list; 2 to 13 the first file with its two cases; 14 and 15 the other. It is made once, and each test
/// changes a copy.
/// </summary>
public sealed class AuditScene(PostgresFixture postgres) : IAsyncLifetime
{
    public const string Files = "/api/v1/customer-files";
    public const string Cases = "/api/v1/cases";
    /// <summary>The document of <see cref="Twice"/>.</summary>
    public const string Number = "ZZ00001K";
    public const string Preparer = "00000000-0000-4000-8000-0000000000c1";
    public const string Worker = "00000000-0000-4000-8000-0000000000c2";
    public const string Reviewer = "00000000-0000-4000-8000-0000000000c4";
    public const string Admin = "00000000-0000-4000-8000-0000000000c5";
    public const string Guest = "00000000-0000-4000-8000-0000000000c6";

    private string _original = null!;

    public Guid Twice { get; private set; }

    public Guid Waiting { get; private set; }

    public Guid FirstCase { get; private set; }

    public Guid SecondCase { get; private set; }

    public async ValueTask InitializeAsync()
    {
        _original = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(_original);
        using var preparer = Client(factory, Preparer, "Analyst");
        using var worker = Client(factory, Worker, "Analyst");
        using var reviewer = Client(factory, Reviewer, "Reviewer");
        using var admin = Client(factory, Admin, "Admin");
        await SendAsync(admin, HttpMethod.Post, "/api/v1/screening-lists", new { edition = "2026-12" }, 201);

        Twice = (Guid)(await SendAsync(preparer, HttpMethod.Post, Files, Body(Number), 201))["id"]!;
        await SendAsync(preparer, HttpMethod.Post, $"{Files}/{Twice}/submission", new { version = 1 }, 200);
        FirstCase = await FinishCaseAsync(worker, "Unclear");
        await SendAsync(reviewer, HttpMethod.Post, $"{Files}/{Twice}/decisions", new { version = 2, kind = "RequestInformation", reason = "Identity" }, 200);
        await SendAsync(preparer, HttpMethod.Put, $"{Files}/{Twice}", Body(null, version: 3), 200);
        await SendAsync(preparer, HttpMethod.Post, $"{Files}/{Twice}/submission", new { version = 4 }, 200);
        SecondCase = await FinishCaseAsync(worker, "FalsePositive");
        await SendAsync(reviewer, HttpMethod.Post, $"{Files}/{Twice}/decisions", new { version = 5, kind = "Approve" }, 200);

        Waiting = (Guid)(await SendAsync(preparer, HttpMethod.Post, Files, SyntheticFile.Body("ZZ000002"), 201))["id"]!;
        await SendAsync(preparer, HttpMethod.Post, $"{Files}/{Waiting}/submission", new { version = 1 }, 200);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>A database of its own for a test, equal to the original.</summary>
    public async Task<string> CopyAsync()
    {
        // PostgreSQL copies only a database that nobody uses.
        await using (var pool = new NpgsqlConnection(_original))
        {
            NpgsqlConnection.ClearPool(pool);
        }

        var name = $"veritier_{Guid.NewGuid():N}";
        await Database.ExecuteAsync(postgres.ConnectionString, $"CREATE DATABASE {name} TEMPLATE {new NpgsqlConnectionStringBuilder(_original).Database}");
        return new NpgsqlConnectionStringBuilder(_original) { Database = name }.ConnectionString;
    }

    /// <summary>As somebody with the rights of the owner of the database: no trigger and no foreign key is in the way.</summary>
    public Task TamperAsync(string database, string sql) =>
        Database.ExecuteAsync(database, "SET session_replication_role = replica; " + sql
            .Replace("{twice}", $"'{Twice}'", StringComparison.Ordinal)
            .Replace("{waiting}", $"'{Waiting}'", StringComparison.Ordinal)
            .Replace("{case1}", $"'{FirstCase}'", StringComparison.Ordinal)
            .Replace("{case2}", $"'{SecondCase}'", StringComparison.Ordinal));

    public static async Task<AuditCheckReport> CheckAsync(string database, KeptHeadInput? kept = null)
    {
        await using var services = new ServiceCollection().AddLogging().AddPersistence(database)
            .AddSingleton(TimeProvider.System).AddSingleton<AuditCheckGate>().AddScoped<CheckAuditTrail>()
            .BuildServiceProvider();
        return await AuditCheck.ReportAsync(services, kept);
    }

    /// <summary>Writes the next entry with a hash that verifies, as a release that knows more actions would.</summary>
    public static async Task AppendAsync(string database, string action, string entityType, Guid entityId, string? stateAfter)
    {
        var last = (await CheckAsync(database)).Head!;
        var entry = Stored(new byte[32]);
        entry = Stored(entry.ComputeHash());
        await Database.ExecuteAsync(database, $"""
            INSERT INTO audit_entries (sequence, format, time, actor_id, actor_roles, action, entity_type, entity_id, state_after, previous_hash, hash)
            VALUES ({entry.Sequence}, 2, '2026-12-30T10:00:00Z', '{Reviewer}', 'Reviewer', '{action}', '{entityType}', '{entityId}',
                {(stateAfter is null ? "NULL" : $"'{stateAfter}'")}, '\x{last.Hash}', '\x{Convert.ToHexString(entry.Hash)}')
            """);

        StoredAuditEntry Stored(byte[] hash) => new()
        {
            Sequence = last.Sequence + 1,
            Format = 2,
            Time = new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero),
            ActorId = new Guid(Reviewer),
            ActorRoles = "Reviewer",
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            StateBefore = null,
            StateAfter = stateAfter,
            ListVersion = null,
            PolicyVersion = null,
            EvidenceHash = null,
            PreviousHash = Convert.FromHexString(last.Hash),
            Hash = hash,
        };
    }

    internal static HttpClient Client(ApiFactory factory, string user, params string[] roles) =>
        factory.CreateClient().WithToken(TestTokens.Create(user, roles: roles));

    internal static async Task<JsonObject> SendAsync(HttpClient client, HttpMethod method, string path, object? body, int expected)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True((HttpStatusCode)expected == response.StatusCode, $"{method} {path}: {response.StatusCode} {text}");
        return text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject();
    }

    /// <summary>The second name of PEP-0004 and another date of birth: Standard, with a case.</summary>
    internal static JsonObject Body(string? number, int? version = null)
    {
        var body = SyntheticFile.Body(number, version, "Quiladran");
        body["familyName"] = "Wexustra-Besomiro";
        return body;
    }

    private async Task<Guid> FinishCaseAsync(HttpClient worker, string finding)
    {
        var id = (Guid)(await SendAsync(worker, HttpMethod.Get, $"{Files}/{Twice}/case", null, 200))["id"]!;
        await SendAsync(worker, HttpMethod.Post, $"{Cases}/{id}/start", new { version = 1 }, 200);
        var hits = (await SendAsync(worker, HttpMethod.Get, $"{Cases}/{id}", null, 200))["hits"]!.AsArray();
        await SendAsync(worker, HttpMethod.Post, $"{Cases}/{id}/findings", new
        {
            version = 2,
            findings = hits.Select(hit => new
            {
                reference = (string?)hit!["reference"],
                finding,
                reason = finding == "FalsePositive" ? "DifferentDateOfBirth" : null,
            }),
        }, 200);
        return id;
    }
}
