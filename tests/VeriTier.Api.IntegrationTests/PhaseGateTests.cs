using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VeriTier.Adapters.DemoData;
using VeriTier.Adapters.Persistence;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// The exit gates over a seeded database. Phase 2: a file goes from draft to submitted to assessed, all of it audited. Phase 3:
/// four eyes on every decision, and a trail that can be checked.
/// </summary>
public sealed class PhaseGateTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>The whole check of ADR-0018 over a seeded database.</summary>
    [Fact]
    public async Task SeededDatabase_ChainEvidenceCopiesAndCases_AllVerify()
    {
        await using var factory = await SeedAsync();

        Assert.Empty(await AuditCheck.RunAsync(factory.Services));

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<VeriTierDbContext>();
        var files = await database.CustomerFiles.AsNoTracking().ToListAsync(_cancellationToken);
        var entries = await database.AuditEntries.AsNoTracking().OrderBy(entry => entry.Sequence).ToListAsync(_cancellationToken);
        Assert.Equal((200, 180, 70, 451), (
            files.Count,
            await database.RiskAssessments.CountAsync(_cancellationToken),
            await database.ReviewCases.CountAsync(_cancellationToken),
            entries.Count));

        // Each file was created, and each submitted one went from draft to submitted once.
        var history = entries.Where(entry => entry.EntityType == nameof(CustomerFile)).ToLookup(entry => entry.EntityId);
        Assert.All(files, file => Assert.Equal(
            file.Status == CustomerFileStatus.Draft
                ? [(AuditAction.CustomerFileCreated, null, "Draft")]
                : [(AuditAction.CustomerFileCreated, null, "Draft"), (AuditAction.CustomerFileSubmitted, "Draft", "Submitted")],
            history[file.Id].Select(entry => (entry.Action, entry.StateBefore, entry.StateAfter))));

        // The entry of a case follows the one of the submission that opened it.
        Assert.All(
            entries.Index().Where(item => item.Item.EntityType == nameof(ReviewCase)),
            item => Assert.Equal(
                (AuditAction.CustomerFileSubmitted, item.Item.ActorId, item.Item.Time),
                (entries[item.Index - 1].Action, entries[item.Index - 1].ActorId, entries[item.Index - 1].Time)));
    }

    /// <summary>The browser goes the same way once, in <c>e2e/seeded</c>.</summary>
    [Fact]
    public async Task SeededDatabase_EveryKindOfDecision_NeedsAnotherPersonAndKeepsTheCheckClean()
    {
        await using var factory = await SeedAsync();
        using var worker = AuditScene.Client(factory, AuditScene.Worker, "Analyst", "Reviewer");
        using var reviewer = AuditScene.Client(factory, AuditScene.Reviewer, "Reviewer");
        using var admin = AuditScene.Client(factory, AuditScene.Admin, "Admin");
        // The people who prepared the demo files. Here somebody signs in with their ids.
        using var creator = AuditScene.Client(factory, DemoUsers.Creator.UserId.ToString(), "Reviewer");
        using var submitter = AuditScene.Client(factory, DemoUsers.Submitter.UserId.ToString(), "Reviewer");
        var cases = (await AuditScene.SendAsync(admin, HttpMethod.Get, $"{AuditScene.Cases}?status=Open", null, 200))["items"]!.AsArray()
            .Where(item => (string?)item!["tier"] == "Enhanced" && (int)item["strongHits"]! + (int)item["weakHits"]! > 0).Take(3).ToList();
        Assert.Equal(3, cases.Count);

        foreach (var (item, decision, state) in cases.Zip(
            new object[]
            {
                new { version = 2, kind = "Approve", statement = true },
                new { version = 2, kind = "Reject", reason = "RiskTooHigh" },
                new { version = 2, kind = "RequestInformation", reason = "Identity" },
            },
            ["Approved", "Rejected", "InformationRequested"]))
        {
            var reviewCase = $"{AuditScene.Cases}/{item!["id"]}";
            var file = $"{AuditScene.Files}/{item["customerFileId"]}";
            await AuditScene.SendAsync(worker, HttpMethod.Post, $"{reviewCase}/start", new { version = 1 }, 200);
            var hits = (await AuditScene.SendAsync(worker, HttpMethod.Get, reviewCase, null, 200))["hits"]!.AsArray();
            await AuditScene.SendAsync(worker, HttpMethod.Post, $"{reviewCase}/findings", new
            {
                version = 2,
                findings = hits.Select(hit => new { reference = (string?)hit!["reference"], finding = "Unclear" }),
            }, 200);

            foreach (var (client, code) in new[] { (creator, "prepared_by_you"), (submitter, "prepared_by_you"), (worker, "worked_by_you") })
            {
                Assert.Equal(code, (string?)(await AuditScene.SendAsync(client, HttpMethod.Post, $"{file}/decisions", decision, 403))["code"]);
            }

            var decided = await AuditScene.SendAsync(reviewer, HttpMethod.Post, $"{file}/decisions", decision, 200);

            Assert.Equal(state, (string?)decided["status"]);
            var history = (await AuditScene.SendAsync(admin, HttpMethod.Get, $"{file}/timeline", null, 200))["items"]!.AsArray();
            Assert.Equal((6, state), (history.Count, (string?)history[^1]!["stateAfter"]));
            var report = await AuditScene.SendAsync(admin, HttpMethod.Post, "/api/v1/audit/check", null, 200);
            Assert.Equal("[]", report["failures"]!.ToJsonString());
        }
    }

    private async Task<ApiFactory> SeedAsync()
    {
        var factory = new ApiFactory(await postgres.CreateDatabaseAsync());
        using var admin = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Admin"]));
        using var published = await admin.PostAsJsonAsync("/api/v1/screening-lists", new { edition = "2026-12" }, _cancellationToken);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, dryRun: false, TextWriter.Null));
        return factory;
    }
}
