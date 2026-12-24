using System.Text.Json.Nodes;
using VeriTier.Adapters.Persistence;

namespace VeriTier.Api.IntegrationTests;

/// <summary>The end of a relationship through the api (ADR-0022). Every test has its own database.</summary>
public sealed class ClosingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private RetentionWorld _world = null!;

    public async ValueTask InitializeAsync()
    {
        _world = new RetentionWorld(await postgres.CreateDatabaseAsync());
        await _world.PublishAsync("first");
    }

    public ValueTask DisposeAsync() => _world.DisposeAsync();

    [Theory]
    [InlineData("Approved", "CustomerRequest")]
    [InlineData("InReview", "NoAnswer")]
    [InlineData("InformationRequested", "EndedByUs")]
    public async Task Close_OpenRelationship_SavesTheFileTheClosingAndTheEntry(string status, string reason)
    {
        var (file, version) = await _world.InStateAsync(status);
        var before = await _world.FileAsync(file);
        _world.Clock.Advance(TimeSpan.FromHours(1));

        var after = await RetentionWorld.CloseAsync(_world.Worker, file, version, reason);

        Assert.Equal(("Closed", version + 1, _world.Clock.GetUtcNow()), ((string?)after["status"], (int)after["version"]!, (DateTimeOffset)after["updatedAt"]!));
        Assert.Equal((string?)before["nextReviewOn"], (string?)after["nextReviewOn"]);
        Assert.True(JsonNode.DeepEquals(after, await _world.FileAsync(file)));
        Assert.Equal($"{reason}:{RetentionWorld.User(2)}:t", await Database.ScalarAsync<string>(_world.Database, """
            SELECT concat_ws(':', reason, closed_by, closed_at = (SELECT updated_at FROM customer_files)) FROM file_closures
            """));
        Assert.Equal($"CustomerFileClosed:CustomerFile:{status}:Closed:{RetentionWorld.User(2)}:32", await Database.ScalarAsync<string>(_world.Database,
            "SELECT concat_ws(':', action, entity_type, state_before, state_after, actor_id, length(evidence_hash)) FROM audit_entries ORDER BY sequence DESC LIMIT 1"));
        // Whoever closed it did not prepare it.
        Assert.Equal(0, await Database.ScalarAsync<long>(_world.Database, $"SELECT count(*) FROM customer_file_preparers WHERE user_id = '{RetentionWorld.User(2)}'"));
        await _world.CleanAsync();
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Submitted")]
    [InlineData("Rejected")]
    [InlineData("Closed")]
    public async Task Close_AnotherState_IsRefusedAndWritesNothing(string status)
    {
        var (file, version) = await _world.InStateAsync(status);
        var entries = await EntriesAsync();

        Assert.Equal("not_closable", Code(await RetentionWorld.CloseAsync(_world.Analyst, file, version, expected: 409)));

        Assert.Equal((status, entries), ((string?)(await _world.FileAsync(file))["status"], await EntriesAsync()));
    }

    [Theory]
    [InlineData(null, 401)]
    [InlineData("", 403)]
    [InlineData("Admin", 403)]
    [InlineData("Analyst", 200)]
    [InlineData("Reviewer", 200)]
    public async Task Close_EachRole_IsAllowedOrRefused(string? roles, int expected)
    {
        var (file, version) = await _world.InStateAsync("Approved");
        using var client = roles is null ? _world.Factory.CreateClient() : _world.Client(9, roles.Split(',', StringSplitOptions.RemoveEmptyEntries));

        await RetentionWorld.CloseAsync(client, file, version, expected: expected);

        Assert.Equal(expected == 200 ? "Closed" : "Approved", (string?)(await _world.FileAsync(file))["status"]);
    }

    [Fact]
    public async Task Close_BadInput_IsRefusedWithoutRepeatingIt()
    {
        var (file, version) = await _world.InStateAsync("Approved");
        var path = $"{RetentionWorld.Files}/{file}/closure";

        var missing = await RetentionWorld.PostAsync(_world.Analyst, path, new { }, 400);
        Assert.Equal("""[{"field":"version","code":"required"},{"field":"reason","code":"required"}]""", missing["errors"]!.ToJsonString());
        foreach (var reason in new[] { "Quiladran", "customerrequest", "0", "" })
        {
            var answer = await RetentionWorld.PostAsync(_world.Analyst, path, new { version, reason }, 400);
            Assert.Equal("reason", (string?)Assert.Single(answer["errors"]!.AsArray())!["field"]);
            Assert.DoesNotContain("Quiladran", answer.ToJsonString(), StringComparison.Ordinal);
        }

        Assert.Equal("stale_version", Code(await RetentionWorld.CloseAsync(_world.Analyst, file, version - 1, expected: 409)));
        Assert.Equal("customer_file_not_found", Code(await RetentionWorld.CloseAsync(_world.Analyst, Guid.NewGuid(), 1, expected: 404)));
        Assert.Equal(0, await Database.ScalarAsync<long>(_world.Database, "SELECT count(*) FROM file_closures"));
    }

    /// <summary>The second one read the file before the first one saved it.</summary>
    [Theory]
    [InlineData("Approved", "closure", "closure")]
    [InlineData("Approved", "closure", "review")]
    [InlineData("Approved", "review", "closure")]
    [InlineData("InReview", "closure", "submission")]
    [InlineData("InReview", "submission", "closure")]
    public async Task Race_ClosingAndAnotherCommand_OnlyTheFirstIsSaved(string status, string first, string second)
    {
        var (file, version) = await _world.InStateAsync(status);
        // The newest assessment is the one with the highest id, which begins with the millisecond.
        _world.Clock.Advance(TimeSpan.FromMilliseconds(1));

        var (_, refused) = await Database.InOrderAsync(
            _world.Database, UnitOfWork.AdvisoryLockKey, () => Command(first, 200), () => Command(second, 409));

        Assert.Equal("stale_version", Code(refused));
        Assert.Equal(version + 1, (int)(await _world.FileAsync(file))["version"]!);
        Assert.Equal(first == "closure" ? 1 : 0, await Database.ScalarAsync<long>(_world.Database, "SELECT count(*) FROM file_closures"));
        await _world.CleanAsync();

        Task<JsonObject> Command(string name, int expected) => name switch
        {
            "closure" => RetentionWorld.CloseAsync(_world.Worker, file, version, expected: expected),
            "review" => _world.StartReviewAsync(file, version, expected: expected),
            _ => RetentionWorld.PostAsync(_world.Preparer, $"{RetentionWorld.Files}/{file}/submission", new { version }, expected),
        };
    }

    private Task<long> EntriesAsync() => Database.ScalarAsync<long>(_world.Database, "SELECT count(*) FROM audit_entries");

    private static string? Code(JsonObject answer) => (string?)answer["code"];
}
