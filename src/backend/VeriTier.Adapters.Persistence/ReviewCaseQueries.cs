using Microsoft.EntityFrameworkCore;
using VeriTier.Application;
using VeriTier.Application.Cases;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.Persistence;

internal sealed class ReviewCaseQueries(VeriTierDbContext database) : IReviewCaseQueries
{
    public async Task<IReadOnlyList<ReviewCaseListItem>> ListAsync(
        ReviewCaseCriteria criteria, int count, CancellationToken cancellationToken)
    {
        var cases = Matching(criteria);
        var newestFirst = criteria.Order == ListOrder.NewestFirst;
        if (criteria.After is { } after)
        {
            cases = newestFirst ? cases.Where(item => item.Id < after) : cases.Where(item => item.Id > after);
        }

        // Ids sort by creation.
        return newestFirst
            ? await Items(cases.OrderByDescending(item => item.Id).Take(count))
                .OrderByDescending(item => item.Id).ToListAsync(cancellationToken)
            : await Items(cases.OrderBy(item => item.Id).Take(count)).OrderBy(item => item.Id).ToListAsync(cancellationToken);
    }

    public Task<int> CountAsync(ReviewCaseCriteria criteria, CancellationToken cancellationToken) =>
        Matching(criteria).CountAsync(cancellationToken);

    public Task<ReviewCaseListItem?> GetLatestOfFileAsync(Guid customerFileId, CancellationToken cancellationToken) =>
        Items(database.ReviewCases.AsNoTracking()
            .Where(item => item.CustomerFileId == customerFileId)
            .OrderByDescending(item => item.Id)
            .Take(1)).SingleOrDefaultAsync(cancellationToken);

    public async Task<ReviewCaseDetails?> GetAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var found = await (
            from item in database.ReviewCases.AsNoTracking()
            where item.Id == id
            join file in database.CustomerFiles.AsNoTracking() on item.CustomerFileId equals file.Id
            join assessment in database.RiskAssessments.AsNoTracking() on item.RiskAssessmentId equals assessment.Id
            join run in database.ScreeningRuns.AsNoTracking() on assessment.ScreeningRunId equals run.Id
            select new
            {
                item.CustomerFileId,
                item.Status,
                item.Version,
                FileStatus = file.Status,
                IsEarlierSubmission = database.RiskAssessments.Any(
                    other => other.CustomerFileId == item.CustomerFileId && other.Id > assessment.Id),
                item.OpenedAt,
                item.StartedAt,
                StartedByYou = item.StartedBy == userId,
                item.FinishedAt,
                FinishedByYou = item.FinishedBy == userId,
                item.Outcome,
                assessment.Tier,
                assessment.Points,
                Customer = new ReviewCaseCustomer
                {
                    GivenName = file.Person.GivenName.Value,
                    FamilyName = file.Person.FamilyName.Value,
                    DateOfBirth = file.Person.DateOfBirth,
                    Nationality = file.Person.Nationality.Code,
                },
                RunId = run.Id,
                run.ScreeningListId,
            }).SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return null;
        }

        // The run has no names, so they come from the list version it used, which never changes.
        var hits = await (
            from hit in database.ScreeningRuns.AsNoTracking().Where(run => run.Id == found.RunId).SelectMany(run => run.Hits)
            join entry in database.ScreeningLists.AsNoTracking().Where(list => list.Id == found.ScreeningListId)
                .SelectMany(list => list.Entries)
                on hit.Reference equals entry.Reference
            select new { Hit = hit, entry.Kind, entry.Name, entry.OtherNames, entry.DateOfBirth, entry.Nationalities })
            .ToListAsync(cancellationToken);
        var findings = await database.ReviewCases.AsNoTracking().Where(item => item.Id == id)
            .SelectMany(item => item.Findings)
            .ToDictionaryAsync(finding => finding.Reference, cancellationToken);

        return new ReviewCaseDetails
        {
            Id = id,
            CustomerFileId = found.CustomerFileId,
            Status = found.Status.ToString(),
            Version = found.Version,
            FileStatus = found.FileStatus.ToString(),
            IsEarlierSubmission = found.IsEarlierSubmission,
            OpenedAt = found.OpenedAt,
            StartedAt = found.StartedAt,
            StartedByYou = found.StartedByYou,
            FinishedAt = found.FinishedAt,
            FinishedByYou = found.FinishedByYou,
            Outcome = found.Outcome?.ToString(),
            Tier = found.Tier.ToString(),
            Points = found.Points,
            Customer = found.IsEarlierSubmission
                || found.FileStatus is CustomerFileStatus.InformationRequested or CustomerFileStatus.InReview or CustomerFileStatus.Closed
                ? null
                : found.Customer,
            Hits =
            [
                .. hits
                    .OrderByDescending(item => item.Hit.Strength)
                    .ThenByDescending(item => Score(item.Hit))
                    .ThenBy(item => item.Hit.Reference, StringComparer.Ordinal)
                    .Select(item => new ReviewCaseHit
                    {
                        Reference = item.Hit.Reference,
                        Kind = item.Kind.ToString(),
                        Name = (item.Hit.NameIndex == 0 ? item.Name : item.OtherNames[item.Hit.NameIndex - 1]).Value,
                        IsMainName = item.Hit.NameIndex == 0,
                        DateOfBirth = item.DateOfBirth,
                        Nationalities = [.. item.Nationalities.Select(country => country.Code)],
                        Score = Score(item.Hit),
                        SameName = item.Hit.SameName,
                        SameDateOfBirth = item.Hit.SameDateOfBirth,
                        SameNationality = item.Hit.SameNationality,
                        Finding = findings.GetValueOrDefault(item.Hit.Reference)?.Finding.ToString(),
                        Reason = findings.GetValueOrDefault(item.Hit.Reference)?.Reason?.ToString(),
                    }),
            ],
        };
    }

    private IQueryable<ReviewCase> Matching(ReviewCaseCriteria criteria)
    {
        var cases = database.ReviewCases.AsNoTracking();
        if (criteria.Status is { } status)
        {
            cases = cases.Where(item => item.Status == status);
        }

        if (criteria.Tier is { } tier)
        {
            cases = cases.Where(item => database.RiskAssessments.Any(
                assessment => assessment.Id == item.RiskAssessmentId && assessment.Tier == tier));
        }

        if (criteria.Hits is { } hits)
        {
            var runs = database.ScreeningRuns.AsNoTracking();
            // As ScreeningHit.StrengthOf, which the database cannot run.
            runs = hits switch
            {
                CaseHits.Strong => runs.Where(run => run.Hits.Any(hit => hit.SameDateOfBirth || hit.SameNationality)),
                CaseHits.OnlyWeak => runs.Where(run =>
                    run.Hits.Any() && !run.Hits.Any(hit => hit.SameDateOfBirth || hit.SameNationality)),
                CaseHits.None => runs.Where(run => !run.Hits.Any()),
                _ => throw new InvalidOperationException($"No filter for the hits {hits}."),
            };
            cases = cases.Where(item => database.RiskAssessments.Any(assessment =>
                assessment.Id == item.RiskAssessmentId && runs.Any(run => run.Id == assessment.ScreeningRunId)));
        }

        if (criteria.Text is { } text)
        {
            var found = database.IdsOfMatching(text);
            cases = cases.Where(item => found.Contains(item.CustomerFileId));
        }

        return cases;
    }

    private static decimal Score(ScreeningRunHit hit) => new NameScore(hit.SortedText, hit.TokenAlignment).Value;

    private IQueryable<ReviewCaseListItem> Items(IQueryable<ReviewCase> cases) =>
        from item in cases
        join file in database.CustomerFiles.AsNoTracking() on item.CustomerFileId equals file.Id
        join assessment in database.RiskAssessments.AsNoTracking() on item.RiskAssessmentId equals assessment.Id
        join run in database.ScreeningRuns.AsNoTracking() on assessment.ScreeningRunId equals run.Id
        select new ReviewCaseListItem
        {
            Id = item.Id,
            CustomerFileId = item.CustomerFileId,
            Status = item.Status.ToString(),
            FileStatus = file.Status.ToString(),
            GivenName = file.Person.GivenName.Value,
            FamilyName = file.Person.FamilyName.Value,
            Tier = assessment.Tier.ToString(),
            Points = assessment.Points,
            // As ScreeningHit.StrengthOf, which the database cannot run.
            StrongHits = run.Hits.Count(hit => hit.SameDateOfBirth || hit.SameNationality),
            WeakHits = run.Hits.Count(hit => !hit.SameDateOfBirth && !hit.SameNationality),
            OpenedAt = item.OpenedAt,
        };
}
