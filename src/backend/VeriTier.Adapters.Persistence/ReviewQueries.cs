using Microsoft.EntityFrameworkCore;
using VeriTier.Application;
using VeriTier.Application.Reviews;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.Persistence;

internal sealed class ReviewQueries(VeriTierDbContext database) : IReviewQueries
{
    public async Task<IReadOnlyList<ReviewFileItem>> ListAsync(
        ReviewCriteria criteria, int count, CancellationToken cancellationToken)
    {
        var files = Matching(criteria);
        var latestFirst = criteria.Order == ListOrder.NewestFirst;
        if (criteria.After is var (dueOn, id))
        {
            files = latestFirst
                ? files.Where(file => file.NextReviewOn < dueOn || (file.NextReviewOn == dueOn && file.Id < id))
                : files.Where(file => file.NextReviewOn > dueOn || (file.NextReviewOn == dueOn && file.Id > id));
        }

        files = latestFirst
            ? files.OrderByDescending(file => file.NextReviewOn).ThenByDescending(file => file.Id)
            : files.OrderBy(file => file.NextReviewOn).ThenBy(file => file.Id);
        var today = criteria.Today;
        var alerts = database.Alerts();
        return await files.Take(count).Select(file => new ReviewFileItem
        {
            Id = file.Id,
            GivenName = file.Person.GivenName.Value,
            FamilyName = file.Person.FamilyName.Value,
            Tier = file.Tier!.Value.ToString(),
            DueOn = file.NextReviewOn!.Value,
            DaysUntilDue = file.NextReviewOn.Value.DayNumber - today.DayNumber,
            // Ids sort by creation.
            StartedAt = file.Status != CustomerFileStatus.InReview ? null : database.FileReviews
                .Where(review => review.CustomerFileId == file.Id)
                .OrderByDescending(review => review.Id)
                .Select(review => (DateTimeOffset?)review.StartedAt)
                .FirstOrDefault(),
            NewHitsOnList = alerts.Where(comparison => comparison.CustomerFileId == file.Id)
                .Select(comparison => (int?)comparison.ListNumber)
                .FirstOrDefault(),
        }).ToListAsync(cancellationToken);
    }

    public Task<int> CountAsync(ReviewCriteria criteria, CancellationToken cancellationToken) =>
        Matching(criteria).CountAsync(cancellationToken);

    public Task<DateOnly?> EarliestAsync(ReviewCriteria criteria, CancellationToken cancellationToken) =>
        Named(criteria).Where(file => file.Status == CustomerFileStatus.Approved).MinAsync(file => file.NextReviewOn, cancellationToken);

    public Task<ReviewFacts?> GetFactsAsync(Guid customerFileId, Guid userId, CancellationToken cancellationToken) =>
        database.CustomerFiles.AsNoTracking().Where(file => file.Id == customerFileId).Select(file => new ReviewFacts
        {
            Status = file.Status,
            Version = file.Version,
            NextReviewOn = file.NextReviewOn,
            Tier = file.Tier,
            // An approved file has no confirmed sanctions match: that can only be rejected (ADR-0017).
            HasConfirmedPep = file.Status == CustomerFileStatus.Approved && database.ReviewCases
                .Where(item => item.CustomerFileId == file.Id && item.RiskAssessmentId == database.RiskAssessments
                    .Where(assessment => assessment.CustomerFileId == file.Id)
                    .OrderByDescending(assessment => assessment.Id)
                    .Select(assessment => assessment.Id)
                    .First())
                .Any(item => item.Findings.Any(finding => finding.Finding == HitFinding.ConfirmedMatch)),
            Current = file.Status != CustomerFileStatus.InReview ? null : database.FileReviews
                .Where(review => review.CustomerFileId == file.Id)
                .OrderByDescending(review => review.Id)
                .Select(review => new CurrentReview
                {
                    Reason = review.Reason.ToString(),
                    DueOn = review.DueOn,
                    StartedAt = review.StartedAt,
                    ByYou = review.StartedBy == userId,
                })
                .FirstOrDefault(),
        }).SingleOrDefaultAsync(cancellationToken);

    public async Task<ListComparison?> GetComparisonAsync(Guid customerFileId, CancellationToken cancellationToken)
    {
        var assessment = await database.Approved().Where(item => item.File.Id == customerFileId)
            .Select(item => (Guid?)item.Assessment.Id).SingleOrDefaultAsync(cancellationToken);
        if (assessment is not { } assessmentId)
        {
            return null;
        }

        var active = await database.ScreeningLists.MaxAsync(list => list.Number, cancellationToken);
        var isWaiting = await database.WaitingFor(active).AnyAsync(item => item.File.Id == customerFileId, cancellationToken);
        var newest = await database.FileComparisons.AsNoTracking()
            .Where(item => item.RiskAssessmentId == assessmentId)
            .OrderByDescending(item => item.ListNumber)
            .Select(item => new { item.Id, item.ScreeningListId, item.ListNumber, item.ComparedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (newest is null)
        {
            return new ListComparison { NotComparedWith = isWaiting ? active : null, Newest = null };
        }

        // The comparison has no names, so they come from its list version, which never changes.
        var hits = await (
            from hit in database.FileComparisons.AsNoTracking().Where(item => item.Id == newest.Id)
                .SelectMany(item => item.Hits).Where(item => item.Novelty != HitNovelty.Known)
            join entry in database.ScreeningLists.AsNoTracking().Where(list => list.Id == newest.ScreeningListId)
                .SelectMany(list => list.Entries)
                on hit.Reference equals entry.Reference
            select new { Hit = hit, entry.Kind, entry.Name, entry.OtherNames }).ToListAsync(cancellationToken);
        return new ListComparison
        {
            NotComparedWith = isWaiting ? active : null,
            Newest = new ComparisonDetails
            {
                ListId = newest.ScreeningListId,
                ListNumber = newest.ListNumber,
                ComparedAt = newest.ComparedAt,
                NewHits =
                [
                    .. hits.Select(item => new NewHitItem
                    {
                        Reference = item.Hit.Reference,
                        Kind = item.Kind.ToString(),
                        Name = (item.Hit.NameIndex == 0 ? item.Name : item.OtherNames[item.Hit.NameIndex - 1]).Value,
                        IsMainName = item.Hit.NameIndex == 0,
                        SortedText = item.Hit.SortedText,
                        TokenAlignment = item.Hit.TokenAlignment,
                        SameDateOfBirth = item.Hit.SameDateOfBirth,
                        SameNationality = item.Hit.SameNationality,
                        Novelty = item.Hit.Novelty.ToString(),
                    })
                        .OrderByDescending(item => item.SameDateOfBirth || item.SameNationality)
                        .ThenByDescending(item => item.Score)
                        .ThenBy(item => item.Reference, StringComparer.Ordinal),
                ],
            },
        };
    }

    /// <summary>With the name and the tier. The rest of the criteria is about the date and the state.</summary>
    private IQueryable<CustomerFile> Named(ReviewCriteria criteria)
    {
        var files = database.CustomerFiles.AsNoTracking();
        if (criteria.Tier is { } tier)
        {
            files = files.Where(file => file.Tier == tier);
        }

        if (criteria.Text is { } text)
        {
            var found = database.IdsOfMatching(text);
            files = files.Where(file => found.Contains(file.Id));
        }

        return files;
    }

    private IQueryable<CustomerFile> Matching(ReviewCriteria criteria)
    {
        var files = Named(criteria);
        var today = criteria.Today;
        var soon = today.AddDays(ReviewCriteria.SoonDays);
        var alerts = database.Alerts();
        // Both states always have the date of an approval.
        return criteria.Status switch
        {
            null => files.Where(file => file.Status == CustomerFileStatus.Approved || file.Status == CustomerFileStatus.InReview),
            ReviewStatus.Overdue => files.Where(file => file.Status == CustomerFileStatus.Approved && file.NextReviewOn <= today),
            ReviewStatus.Within90Days => files.Where(
                file => file.Status == CustomerFileStatus.Approved && file.NextReviewOn > today && file.NextReviewOn <= soon),
            ReviewStatus.Later => files.Where(file => file.Status == CustomerFileStatus.Approved && file.NextReviewOn > soon),
            ReviewStatus.NewHits => files.Where(file => alerts.Any(comparison => comparison.CustomerFileId == file.Id)),
            ReviewStatus.InReview => files.Where(file => file.Status == CustomerFileStatus.InReview),
            _ => throw new InvalidOperationException($"No files for the status {criteria.Status}."),
        };
    }
}
