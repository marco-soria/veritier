using Microsoft.EntityFrameworkCore;
using VeriTier.Application.Decisions;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Adapters.Persistence;

internal sealed class DecisionQueries(VeriTierDbContext database) : IDecisionQueries
{
    public async Task<IReadOnlyList<WaitingFileItem>> ListWaitingAsync(
        DueDiligenceTier? tier, Guid? after, int count, CancellationToken cancellationToken)
    {
        var assessments = database.RiskAssessments.AsNoTracking();
        // Ids sort by creation, so the newest assessment of a file has the highest.
        var newest = assessments.Where(item => !assessments.Any(
            other => other.CustomerFileId == item.CustomerFileId && other.Id > item.Id));
        if (tier is not null)
        {
            newest = newest.Where(item => item.Tier == tier);
        }

        if (after is { } cursor)
        {
            newest = newest.Where(item => item.Id > cursor);
        }

        return await (
            from assessment in newest
            join file in database.CustomerFiles.AsNoTracking() on assessment.CustomerFileId equals file.Id
            join run in database.ScreeningRuns.AsNoTracking() on assessment.ScreeningRunId equals run.Id
            join item in database.ReviewCases.AsNoTracking() on assessment.Id equals item.RiskAssessmentId into cases
            from reviewCase in cases.DefaultIfEmpty()
            where file.Status == CustomerFileStatus.Submitted
                // As DecisionRule, which the database cannot run: the case is finished, or none is needed.
                && (reviewCase!.Outcome != null
                    || (reviewCase == null && assessment.Tier != DueDiligenceTier.Enhanced && !run.Hits.Any()))
            orderby assessment.Id
            select new WaitingFileItem
            {
                Id = file.Id,
                GivenName = file.Person.GivenName.Value,
                FamilyName = file.Person.FamilyName.Value,
                Tier = assessment.Tier.ToString(),
                Points = assessment.Points,
                SubmittedAt = file.SubmittedAt!.Value,
                CaseOutcome = reviewCase!.Outcome == null ? null : reviewCase.Outcome.ToString(),
                AssessmentId = assessment.Id,
            }).Take(count).ToListAsync(cancellationToken);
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
}
