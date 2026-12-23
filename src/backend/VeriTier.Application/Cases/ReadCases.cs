using VeriTier.Domain;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Application.Cases;

/// <summary>The queue, oldest first.</summary>
public sealed class ListReviewCases(IReviewCaseQueries queries)
{
    public const int PageSize = 50;

    /// <summary>The filter is an exact name of its closed list. Null does not filter.</summary>
    public async Task<Result<ReviewCasePage>> ExecuteAsync(string? status, Guid? after, CancellationToken cancellationToken)
    {
        ReviewCaseStatus? wanted = null;
        if (status is not null)
        {
            var parsed = ClosedList.Parse<ReviewCaseStatus>("status", status);
            if (parsed.Failure is not null)
            {
                return parsed.Failure;
            }

            wanted = parsed.Value;
        }

        // One more than a page tells whether there is another.
        var cases = await queries.ListAsync(wanted, after, PageSize + 1, cancellationToken);
        return cases.Count > PageSize
            ? new ReviewCasePage([.. cases.Take(PageSize)], cases[PageSize - 1].Id)
            : new ReviewCasePage(cases, null);
    }
}

/// <summary>A case with the customer and each entry side by side.</summary>
public sealed class GetReviewCase(IReviewCaseQueries queries)
{
    public async Task<Result<ReviewCaseDetails>> ExecuteAsync(Actor actor, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var details = await queries.GetAsync(id, actor.UserId, cancellationToken);
        return details is null ? new CaseNotFound() : details;
    }
}

/// <summary>The newest case of a customer file.</summary>
public sealed class GetCaseOfCustomerFile(IReviewCaseQueries queries)
{
    public async Task<Result<ReviewCaseListItem>> ExecuteAsync(Guid customerFileId, CancellationToken cancellationToken)
    {
        var item = await queries.GetLatestOfFileAsync(customerFileId, cancellationToken);
        return item is null ? new CaseNotFound() : item;
    }
}
