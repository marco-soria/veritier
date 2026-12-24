using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VeriTier.Adapters.Persistence;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Api.IntegrationTests;

/// <summary>The whole check of ADR-0014, ADR-0016 and ADR-0017 over a database.</summary>
internal static class AuditCheck
{
    private static readonly Dictionary<AuditAction, DecisionKind> _decisions = new()
    {
        [AuditAction.CustomerFileApproved] = DecisionKind.Approve,
        [AuditAction.CustomerFileRejected] = DecisionKind.Reject,
        [AuditAction.InformationRequested] = DecisionKind.RequestInformation,
    };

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
        var decisions = await database.CustomerFileDecisions.AsNoTracking().ToListAsync(cancellationToken);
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
        foreach (var (action, kind) in _decisions)
        {
            Compare("decision", action, decisions.Where(item => item.Kind == kind)
                .Select(item => (item.CustomerFileId, DecisionEvidence.ComputeHash(item))));
        }

        foreach (var entry in entries.Where(entry => entry.EvidenceHash is not null
            && !_decisions.ContainsKey(entry.Action)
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
        }

        // The state and the next review of each file, against its newest decision and submission and its last entry.
        var states = entries.Where(entry => entry.EntityType == nameof(CustomerFile)).ToLookup(entry => entry.EntityId);
        foreach (var file in files)
        {
            var assessment = newest.GetValueOrDefault(file.Id);
            var decision = decisions.SingleOrDefault(item => item.RiskAssessmentId == assessment?.Id);
            var expected = assessment is null ? CustomerFileStatus.Draft
                : decision is null ? CustomerFileStatus.Submitted
                : CustomerFileDecision.StatusAfter(decision.Kind);
            Expect(file.Status == expected && states[file.Id].LastOrDefault()?.StateAfter == file.Status.ToString(), $"file state {file.Id}");
            Expect(file.NextReviewOn == decision?.NextReviewOn, $"next review {file.Id}");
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

        // Four-eyes, from the trail. An entry of a case has no file: the case names it, and the link counts only while the
        // evidence of the submission or of the finished case covers it.
        var filesOfAssessments = assessments
            .Where(item => HasEvidence(AuditAction.CustomerFileSubmitted, item.CustomerFileId, AssessmentEvidence.ComputeHash(runs[item.ScreeningRunId], item)))
            .ToDictionary(item => item.Id, item => item.CustomerFileId);
        var filesOfCases = cases
            .Where(item => filesOfAssessments.GetValueOrDefault(item.RiskAssessmentId) == item.CustomerFileId
                && (item.FinishedAt is null || HasEvidence(AuditAction.ReviewCaseFinished, item.Id, ReviewCaseEvidence.ComputeHash(item))))
            .ToDictionary(item => item.Id, item => item.CustomerFileId);
        var involved = new HashSet<(Guid User, Guid File)>();
        foreach (var entry in entries)
        {
            if (entry.Action is AuditAction.CustomerFileCreated or AuditAction.CustomerFileEdited or AuditAction.CustomerFileSubmitted)
            {
                involved.Add((entry.ActorId, entry.EntityId));
            }
            else if (entry.Action is AuditAction.ReviewCaseStarted or AuditAction.ReviewCaseFinished)
            {
                Expect(filesOfCases.ContainsKey(entry.EntityId), $"four-eyes without the file of case {entry.EntityId}");
                involved.Add((entry.ActorId, filesOfCases.GetValueOrDefault(entry.EntityId)));
            }
            else if (_decisions.ContainsKey(entry.Action))
            {
                Expect(!involved.Contains((entry.ActorId, entry.EntityId)), $"four-eyes {entry.EntityId}");
                Expect(
                    decisions.Any(item => item.DecidedBy == entry.ActorId && item.DecidedAt == entry.Time && item.CustomerFileId == entry.EntityId),
                    $"decider {entry.EntityId}");
            }
        }

        return problems;

        bool HasEvidence(AuditAction action, Guid id, byte[] hash) =>
            entries.Any(entry => entry.Action == action && entry.EntityId == id && entry.EvidenceHash?.SequenceEqual(hash) == true);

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
