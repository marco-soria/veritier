using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VeriTier.Adapters.Persistence;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Api.IntegrationTests;

/// <summary>The whole check of ADR-0014 and ADR-0016 over a database.</summary>
internal static class AuditCheck
{
    /// <returns>What does not verify, each with the id of its row. Empty when the database is intact.</returns>
    public static async Task<List<string>> RunAsync(IServiceProvider services)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<VeriTierDbContext>();
        var files = await database.CustomerFiles.AsNoTracking().ToListAsync(cancellationToken);
        var runs = await database.ScreeningRuns.AsNoTracking().ToDictionaryAsync(run => run.Id, cancellationToken);
        var assessments = await database.RiskAssessments.AsNoTracking().ToListAsync(cancellationToken);
        var cases = await database.ReviewCases.AsNoTracking().ToListAsync(cancellationToken);
        var entries = await database.AuditEntries.AsNoTracking().OrderBy(entry => entry.Sequence).ToListAsync(cancellationToken);
        var problems = new List<string>();

        // The chain.
        var previous = new byte[32];
        foreach (var (index, entry) in entries.Index())
        {
            Expect(entry.Sequence == index + 1 && entry.PreviousHash.SequenceEqual(previous) && entry.ComputeHash().SequenceEqual(entry.Hash),
                $"chain {entry.Sequence}");
            previous = entry.Hash;
        }

        // The evidence, in both directions. The action says what an entry has evidence of.
        Compare(
            "assessment",
            AuditAction.CustomerFileSubmitted,
            assessments.Select(item => (item.CustomerFileId, AssessmentEvidence.ComputeHash(runs[item.ScreeningRunId], item))));
        Compare(
            "case",
            AuditAction.ReviewCaseFinished,
            cases.Where(item => item.FinishedAt is not null).Select(item => (item.Id, ReviewCaseEvidence.ComputeHash(item))));
        foreach (var entry in entries.Where(entry => entry.EvidenceHash is not null
            && entry.Action is not (AuditAction.CustomerFileSubmitted or AuditAction.ReviewCaseFinished)))
        {
            problems.Add($"unexpected evidence {entry.Sequence}");
        }

        // The copy of the tier on the file.
        var newest = assessments.GroupBy(item => item.CustomerFileId).ToDictionary(group => group.Key, group => group.MaxBy(item => item.Id)!);
        foreach (var file in files)
        {
            var assessment = newest.GetValueOrDefault(file.Id);
            Expect((file.Tier, file.Points) == (assessment?.Tier, assessment?.Points), $"copy {file.Id}");
            Expect(file.Status == CustomerFileStatus.Draft == (assessment is null), $"submitted {file.Id}");
        }

        // Every assessment that needs a case has one, and no other has.
        var needed = assessments.Where(item => ReviewCase.IsNeeded(runs[item.ScreeningRunId], item))
            .Select(item => (item.Id, item.CustomerFileId)).ToHashSet();
        var opened = cases.Select(item => (item.RiskAssessmentId, item.CustomerFileId)).ToHashSet();
        problems.AddRange(needed.Except(opened).Select(item => $"missing case {item.CustomerFileId}"));
        problems.AddRange(opened.Except(needed).Select(item => $"needless case {item.CustomerFileId}"));

        // What a case says about itself, against its entries.
        var history = entries.Where(entry => entry.EntityType == nameof(ReviewCase)).ToLookup(entry => entry.EntityId);
        problems.AddRange(history.Select(group => group.Key).Except(cases.Select(item => item.Id)).Select(id => $"deleted case {id}"));
        foreach (var item in cases)
        {
            var own = history[item.Id].ToArray();
            var start = own.SingleOrDefault(entry => entry.Action == AuditAction.ReviewCaseStarted);
            var finish = own.SingleOrDefault(entry => entry.Action == AuditAction.ReviewCaseFinished);
            Expect(own.LastOrDefault()?.StateAfter == item.Status.ToString(), $"state {item.Id}");
            Expect(own.SingleOrDefault(entry => entry.Action == AuditAction.ReviewCaseOpened)?.Time == item.OpenedAt, $"opening {item.Id}");
            Expect((start?.ActorId, start?.Time) == (item.StartedBy, item.StartedAt), $"starter {item.Id}");
            Expect((finish?.ActorId, finish?.Time) == (item.FinishedBy, item.FinishedAt), $"finisher {item.Id}");
            Expect(finish?.StateAfter == item.Outcome?.ToString(), $"outcome {item.Id}");
        }

        return problems;

        void Compare(string what, AuditAction action, IEnumerable<(Guid Id, byte[] Hash)> stored)
        {
            var actual = stored.Select(item => (item.Id, Hash: Convert.ToHexString(item.Hash))).ToHashSet();
            var audited = entries.Where(entry => entry.Action == action)
                .Select(entry => (Id: entry.EntityId, Hash: Convert.ToHexString(entry.EvidenceHash ?? []))).ToHashSet();
            problems.AddRange(actual.Except(audited).Select(item => $"{what} without entry {item.Id}"));
            problems.AddRange(audited.Except(actual).Select(item => $"entry without {what} {item.Id}"));
        }

        void Expect(bool isTrue, string problem)
        {
            if (!isTrue)
            {
                problems.Add(problem);
            }
        }
    }
}
