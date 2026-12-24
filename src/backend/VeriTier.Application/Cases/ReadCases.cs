using VeriTier.Domain;
using VeriTier.Domain.Cases;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Application.Cases;

/// <summary>As the caller sent it. Null does not filter, and without an order the oldest case comes first.</summary>
public sealed class ReviewCaseListInput
{
    public string? Text { get; init; }

    public string? Status { get; init; }

    public string? Tier { get; init; }

    public string? Hits { get; init; }

    public string? Order { get; init; }

    public Guid? After { get; init; }
}

/// <summary>What the screening of a case found.</summary>
public enum CaseHits
{
    /// <summary>At least one strong hit.</summary>
    Strong,

    OnlyWeak,

    /// <summary>The case exists because the tier is Enhanced.</summary>
    None,
}

public sealed class ReviewCaseCriteria
{
    public required SearchText? Text { get; init; }

    public required ReviewCaseStatus? Status { get; init; }

    public required DueDiligenceTier? Tier { get; init; }

    public required CaseHits? Hits { get; init; }

    public required ListOrder Order { get; init; }

    /// <summary>The last case of the page before. A position in the order, so any id gives an answer.</summary>
    public required Guid? After { get; init; }
}

public sealed class ListReviewCases(IReviewCaseQueries queries)
{
    public async Task<Result<ListPage<ReviewCaseListItem>>> ExecuteAsync(
        ReviewCaseListInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var reader = new CriteriaReader();
        var criteria = new ReviewCaseCriteria
        {
            Text = reader.Text(input.Text),
            Status = reader.Choice<ReviewCaseStatus>("status", input.Status),
            Tier = reader.Choice<DueDiligenceTier>("tier", input.Tier),
            Hits = reader.Choice<CaseHits>("hits", input.Hits),
            Order = reader.Choice<ListOrder>("order", input.Order) ?? ListOrder.OldestFirst,
            After = input.After,
        };
        return reader.Errors.Count > 0
            ? new InvalidFields(reader.Errors)
            : await ListPage<ReviewCaseListItem>.ReadAsync(
                count => queries.ListAsync(criteria, count, cancellationToken),
                () => queries.CountAsync(criteria, cancellationToken),
                input.After is null,
                item => item.Id.ToString("D"));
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
