using Microsoft.EntityFrameworkCore;
using VeriTier.Application.RiskScoring;

namespace VeriTier.Adapters.Persistence;

internal sealed class AssessmentQueries(VeriTierDbContext database) : IAssessmentQueries
{
    public async Task<AssessmentDetails?> GetLatestAsync(Guid customerFileId, CancellationToken cancellationToken)
    {
        // Ids sort by creation.
        var assessment = await database.RiskAssessments.AsNoTracking()
            .Where(item => item.CustomerFileId == customerFileId)
            .OrderByDescending(item => item.Id)
            .Select(item => new
            {
                item.ScreeningRunId,
                item.PolicyVersion,
                item.Tier,
                item.Points,
                item.AssessedAt,
                item.Rules,
                Contributions = item.Contributions.OrderBy(contribution => contribution.Position).ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (assessment is null)
        {
            return null;
        }

        var run = await database.ScreeningRuns.AsNoTracking()
            .Where(item => item.Id == assessment.ScreeningRunId)
            .Select(item => new { item.ScreeningListId, item.ListNumber, item.RuleVersion, item.Threshold })
            .SingleAsync(cancellationToken);
        // The run has no names, so they come from the list version it used, which never changes.
        var hits = await (
            from hit in database.ScreeningRuns.AsNoTracking().Where(item => item.Id == assessment.ScreeningRunId)
                .SelectMany(item => item.Hits)
            join entry in database.ScreeningLists.AsNoTracking().Where(list => list.Id == run.ScreeningListId)
                .SelectMany(list => list.Entries)
                on hit.Reference equals entry.Reference
            select new { Hit = hit, entry.Kind, entry.Name, entry.OtherNames }).ToListAsync(cancellationToken);

        return new AssessmentDetails
        {
            PolicyVersion = assessment.PolicyVersion,
            Tier = assessment.Tier.ToString(),
            Points = assessment.Points,
            AssessedAt = assessment.AssessedAt,
            Rules = [.. assessment.Rules.Select(rule => rule.ToString())],
            Contributions =
            [
                .. assessment.Contributions.Select(item => new ContributionItem
                {
                    Factor = item.Factor.ToString(),
                    Value = item.Value,
                    Causes = [.. item.Causes.Select(cause => cause.ToString())],
                    Points = item.Points,
                }),
            ],
            Run = new ScreeningRunDetails
            {
                ListId = run.ScreeningListId,
                ListNumber = run.ListNumber,
                RuleVersion = run.RuleVersion,
                Threshold = run.Threshold,
                Hits =
                [
                    .. hits
                        .OrderByDescending(item => item.Hit.Strength)
                        .ThenByDescending(item => Math.Max(item.Hit.SortedText, item.Hit.TokenAlignment))
                        .ThenBy(item => item.Hit.Reference, StringComparer.Ordinal)
                        .Select(item => new HitItem
                        {
                            Reference = item.Hit.Reference,
                            Kind = item.Kind.ToString(),
                            Name = (item.Hit.NameIndex == 0 ? item.Name : item.OtherNames[item.Hit.NameIndex - 1]).Value,
                            IsMainName = item.Hit.NameIndex == 0,
                            SortedText = item.Hit.SortedText,
                            TokenAlignment = item.Hit.TokenAlignment,
                            SameDateOfBirth = item.Hit.SameDateOfBirth,
                            SameNationality = item.Hit.SameNationality,
                        }),
                ],
            },
        };
    }
}
