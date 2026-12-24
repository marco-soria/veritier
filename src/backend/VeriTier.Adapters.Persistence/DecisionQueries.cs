using Microsoft.EntityFrameworkCore;
using VeriTier.Application;
using VeriTier.Application.Decisions;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Adapters.Persistence;

internal sealed class DecisionQueries(VeriTierDbContext database) : IDecisionQueries
{
    public async Task<IReadOnlyList<DecisionFileItem>> ListAsync(
        DecisionCriteria criteria, Guid userId, int count, CancellationToken cancellationToken)
    {
        var files = Matching(criteria);
        var newestFirst = criteria.Order == ListOrder.NewestFirst;
        var byDecision = criteria.State != DecisionState.Waiting;
        if (criteria.After is var (time, id))
        {
            files = (byDecision, newestFirst) switch
            {
                (true, true) => files.Where(row => row.Decision!.DecidedAt < time || (row.Decision.DecidedAt == time && row.File.Id < id)),
                (true, false) => files.Where(row => row.Decision!.DecidedAt > time || (row.Decision.DecidedAt == time && row.File.Id > id)),
                (false, true) => files.Where(row => row.File.SubmittedAt < time || (row.File.SubmittedAt == time && row.File.Id < id)),
                (false, false) => files.Where(row => row.File.SubmittedAt > time || (row.File.SubmittedAt == time && row.File.Id > id)),
            };
        }

        files = (byDecision, newestFirst) switch
        {
            (true, true) => files.OrderByDescending(row => row.Decision!.DecidedAt).ThenByDescending(row => row.File.Id),
            (true, false) => files.OrderBy(row => row.Decision!.DecidedAt).ThenBy(row => row.File.Id),
            (false, true) => files.OrderByDescending(row => row.File.SubmittedAt).ThenByDescending(row => row.File.Id),
            (false, false) => files.OrderBy(row => row.File.SubmittedAt).ThenBy(row => row.File.Id),
        };
        return await files.Take(count).Select(row => new DecisionFileItem
        {
            Id = row.File.Id,
            GivenName = row.File.Person.GivenName.Value,
            FamilyName = row.File.Person.FamilyName.Value,
            Tier = row.Assessment.Tier.ToString(),
            Points = row.Assessment.Points,
            SubmittedAt = row.File.SubmittedAt!.Value,
            CaseOutcome = row.Case!.Outcome == null ? null : row.Case.Outcome.ToString(),
            Decision = row.Decision == null ? null : new DecisionItem
            {
                Kind = row.Decision.Kind.ToString(),
                Reason = row.Decision.Reason == null ? null : row.Decision.Reason.ToString(),
                Statement = row.Decision.Statement,
                DecidedAt = row.Decision.DecidedAt,
                ByYou = row.Decision.DecidedBy == userId,
                NextReviewOn = row.Decision.NextReviewOn,
            },
        }).ToListAsync(cancellationToken);
    }

    public Task<int> CountAsync(DecisionCriteria criteria, CancellationToken cancellationToken) =>
        Matching(criteria).CountAsync(cancellationToken);

    private IQueryable<Row> Matching(DecisionCriteria criteria)
    {
        var assessments = database.RiskAssessments.AsNoTracking();
        // Ids sort by creation, so the newest assessment of a file has the highest.
        var newest = assessments.Where(item => !assessments.Any(
            other => other.CustomerFileId == item.CustomerFileId && other.Id > item.Id));
        if (criteria.Tier is { } tier)
        {
            newest = newest.Where(item => item.Tier == tier);
        }

        if (criteria.Text is { } text)
        {
            var found = database.IdsOfMatching(text);
            newest = newest.Where(item => found.Contains(item.CustomerFileId));
        }

        // A decided file keeps its state until it is submitted again, so its newest decision is on its newest assessment. A file
        // that waits has none there.
        var rows =
            from assessment in newest
            join file in database.CustomerFiles.AsNoTracking() on assessment.CustomerFileId equals file.Id
            join item in database.ReviewCases.AsNoTracking() on assessment.Id equals item.RiskAssessmentId into cases
            from reviewCase in cases.DefaultIfEmpty()
            join item in database.CustomerFileDecisions.AsNoTracking() on assessment.Id equals item.RiskAssessmentId into decisions
            from decision in decisions.DefaultIfEmpty()
            select new Row { File = file, Assessment = assessment, Case = reviewCase, Decision = decision };
        if (criteria.State != DecisionState.Waiting)
        {
            var status = criteria.State switch
            {
                DecisionState.Approved => CustomerFileStatus.Approved,
                DecisionState.Rejected => CustomerFileStatus.Rejected,
                DecisionState.InformationRequested => CustomerFileStatus.InformationRequested,
                _ => throw new InvalidOperationException($"No files for the state {criteria.State}."),
            };
            return rows.Where(row => row.File.Status == status);
        }

        // As DecisionRule, which the database cannot run: the case is finished, or none is needed.
        var waiting = rows.Where(row => row.File.Status == CustomerFileStatus.Submitted
            && (row.Case!.Outcome != null
                || (row.Case == null && row.Assessment.Tier != DueDiligenceTier.Enhanced
                    && !database.ScreeningRuns.Any(run => run.Id == row.Assessment.ScreeningRunId && run.Hits.Any()))));
        return criteria.Ending switch
        {
            null => waiting,
            CaseEnding.NoCase => waiting.Where(row => row.Case == null),
            CaseEnding.Dismissed => waiting.Where(row => row.Case!.Outcome == ReviewOutcome.Dismissed),
            CaseEnding.Escalated => waiting.Where(row => row.Case!.Outcome == ReviewOutcome.Escalated),
            _ => throw new InvalidOperationException($"No filter for the ending {criteria.Ending}."),
        };
    }

    public async Task<IReadOnlyList<DecisionItem>?> ListOfFileAsync(
        Guid customerFileId, Guid userId, CancellationToken cancellationToken)
    {
        if (!await database.CustomerFiles.AnyAsync(file => file.Id == customerFileId, cancellationToken))
        {
            return null;
        }

        return await database.CustomerFileDecisions.AsNoTracking()
            .Where(decision => decision.CustomerFileId == customerFileId)
            .OrderByDescending(decision => decision.Id)
            .Select(decision => new DecisionItem
            {
                Kind = decision.Kind.ToString(),
                Reason = decision.Reason == null ? null : decision.Reason.ToString(),
                Statement = decision.Statement,
                DecidedAt = decision.DecidedAt,
                ByYou = decision.DecidedBy == userId,
                NextReviewOn = decision.NextReviewOn,
            }).ToListAsync(cancellationToken);
    }

    private sealed class Row
    {
        public required CustomerFile File { get; init; }

        public required RiskAssessment Assessment { get; init; }

        public required ReviewCase? Case { get; init; }

        public required CustomerFileDecision? Decision { get; init; }
    }
}
