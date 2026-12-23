using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VeriTier.Adapters.Persistence;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Api.IntegrationTests;

/// <summary>The exit gate of Phase 2: a seeded file goes from draft to submitted to assessed, all of it audited.</summary>
public sealed class PhaseGateTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>Steps 1 to 5 of ADR-0014 over the whole seeded database.</summary>
    [Fact]
    public async Task SeededDatabase_ChainEvidenceAndCopies_AllVerify()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(connection);
        using var admin = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Admin"]));
        using (var published = await admin.PostAsJsonAsync("/api/v1/screening-lists", new { edition = "2026-12" }, _cancellationToken))
        {
            Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        }

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, dryRun: false, TextWriter.Null));

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<VeriTierDbContext>();
        var files = await database.CustomerFiles.AsNoTracking().ToListAsync(_cancellationToken);
        var runs = await database.ScreeningRuns.AsNoTracking().ToDictionaryAsync(run => run.Id, _cancellationToken);
        var assessments = await database.RiskAssessments.AsNoTracking().ToListAsync(_cancellationToken);
        var entries = await database.AuditEntries.AsNoTracking().OrderBy(entry => entry.Sequence).ToListAsync(_cancellationToken);
        Assert.Equal((200, 180, 180, 381), (files.Count, runs.Count, assessments.Count, entries.Count));

        // 1. The chain.
        var previous = new byte[32];
        foreach (var (index, entry) in entries.Index())
        {
            Assert.Equal(index + 1, entry.Sequence);
            Assert.Equal(previous, entry.PreviousHash);
            Assert.Equal(entry.ComputeHash(), entry.Hash);
            previous = entry.Hash;
        }

        // 2 to 4. Every assessment has its audit entry, and every entry with evidence has its assessment.
        var expected = assessments.Select(assessment => (
            assessment.CustomerFileId, Convert.ToHexString(AssessmentEvidence.ComputeHash(runs[assessment.ScreeningRunId], assessment))));
        var audited = entries.Where(entry => entry.EvidenceHash is not null)
            .Select(entry => (entry.EntityId, Convert.ToHexString(entry.EvidenceHash!)));
        Assert.Equal(expected.Order(), audited.Order());

        // 5. The copy on the file.
        var newest = assessments.GroupBy(assessment => assessment.CustomerFileId)
            .ToDictionary(group => group.Key, group => group.MaxBy(assessment => assessment.AssessedAt)!);
        Assert.All(files, file => Assert.Equal(
            newest.TryGetValue(file.Id, out var assessment) ? (assessment.Tier, assessment.Points) : (null, null),
            (file.Tier, file.Points)));

        // Each file was created, and each submitted one went from draft to submitted once.
        var history = entries.Where(entry => entry.EntityType == nameof(CustomerFile)).ToLookup(entry => entry.EntityId);
        Assert.All(files, file => Assert.Equal(
            file.Status == CustomerFileStatus.Draft
                ? [(AuditAction.CustomerFileCreated, null, "Draft")]
                : [(AuditAction.CustomerFileCreated, null, "Draft"), (AuditAction.CustomerFileSubmitted, "Draft", "Submitted")],
            history[file.Id].Select(entry => (entry.Action, entry.StateBefore, entry.StateAfter))));
    }
}
