using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VeriTier.Adapters.Persistence;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Api.IntegrationTests;

/// <summary>The exit gate of Phase 2: a seeded file goes from draft to submitted to assessed, all of it audited.</summary>
public sealed class PhaseGateTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>The whole check of ADR-0014 and ADR-0016 over a seeded database.</summary>
    [Fact]
    public async Task SeededDatabase_ChainEvidenceCopiesAndCases_AllVerify()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(connection);
        using var admin = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Admin"]));
        using (var published = await admin.PostAsJsonAsync("/api/v1/screening-lists", new { edition = "2026-12" }, _cancellationToken))
        {
            Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        }

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, dryRun: false, TextWriter.Null));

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
}
