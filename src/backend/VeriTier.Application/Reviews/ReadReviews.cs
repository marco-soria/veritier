using System.Globalization;
using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Reviews;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Application.Reviews;

/// <summary>The states of a file in the queue. The days are counted in UTC.</summary>
public enum ReviewStatus
{
    /// <summary>Approved, and its date is today or earlier.</summary>
    Overdue,

    /// <summary>Approved, and its date is one of the next 90 days, without today.</summary>
    Within90Days,

    /// <summary>Approved, and its date is after those.</summary>
    Later,

    InReview,

    /// <summary>Approved, and a comparison with a newer list found new hits. It says nothing about the date.</summary>
    NewHits,
}

/// <summary>As the caller sent it. Null does not filter, and without an order the earliest date comes first.</summary>
public sealed class ReviewListInput
{
    public string? Text { get; init; }

    public string? Status { get; init; }

    public string? Tier { get; init; }

    public string? Order { get; init; }

    public string? After { get; init; }
}

/// <summary>
/// A place in the order: a date and, among equal dates, the id of a file. A position, so any date and id give an answer, also
/// when that file has moved.
/// </summary>
public readonly record struct ReviewCursor(DateOnly DueOn, Guid Id)
{
    private const string DateFormat = "yyyy-MM-dd";

    public static ReviewCursor? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        // The length, because Guid ignores white space at both ends.
        return text.Length == DateFormat.Length + 1 + 36 && text[DateFormat.Length] == '_'
            && DateOnly.TryParseExact(text[..DateFormat.Length], DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dueOn)
            && Guid.TryParseExact(text[(DateFormat.Length + 1)..], "D", out var id)
                ? new ReviewCursor(dueOn, id)
                : null;
    }

    public override string ToString() => $"{DueOn.ToString(DateFormat, CultureInfo.InvariantCulture)}_{Id:D}";
}

public sealed class ReviewCriteria
{
    public const int SoonDays = 90;

    public required SearchText? Text { get; init; }

    public required ReviewStatus? Status { get; init; }

    public required DueDiligenceTier? Tier { get; init; }

    /// <summary><see cref="ListOrder.OldestFirst"/> is the earliest date first.</summary>
    public required ListOrder Order { get; init; }

    public required ReviewCursor? After { get; init; }

    /// <summary>In UTC.</summary>
    public required DateOnly Today { get; init; }
}

/// <summary>
/// The approved files and those in review. Nothing runs in the background: a file is due by comparing its date when somebody
/// reads (ADR-0020).
/// </summary>
public sealed class ListReviewFiles(IReviewQueries queries, TimeProvider clock)
{
    public async Task<Result<ReviewPage>> ExecuteAsync(ReviewListInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var reader = new CriteriaReader();
        var criteria = new ReviewCriteria
        {
            Text = reader.Text(input.Text),
            Status = reader.Choice<ReviewStatus>("status", input.Status),
            Tier = reader.Choice<DueDiligenceTier>("tier", input.Tier),
            Order = reader.Choice<ListOrder>("order", input.Order) ?? ListOrder.OldestFirst,
            After = input.After is null ? null : ReviewCursor.Parse(input.After),
            Today = ReviewRule.Today(clock.GetUtcNow()),
        };
        if (input.After is not null && criteria.After is null)
        {
            reader.Errors.Add(new FieldError("after", FieldCodes.Invalid));
        }

        if (reader.Errors.Count > 0)
        {
            return new InvalidFields(reader.Errors);
        }

        // One more than a page tells whether there is another.
        const int size = ListPage<ReviewFileItem>.Size;
        var items = await queries.ListAsync(criteria, size + 1, cancellationToken);
        var hasMore = items.Count > size;
        var next = hasMore ? new ReviewCursor(items[size - 1].DueOn, items[size - 1].Id).ToString() : null;
        if (criteria.After is not null)
        {
            return new ReviewPage([.. items.Take(size)], next, null, null);
        }

        var total = hasMore ? await queries.CountAsync(criteria, cancellationToken) : items.Count;
        var earliest = await queries.EarliestAsync(criteria, cancellationToken);
        return new ReviewPage([.. items.Take(size)], next, total, earliest > criteria.Today ? earliest : null);
    }
}

/// <summary>Whether the user can start a review of a file now, or why not, and the review that is running.</summary>
public sealed class GetReviewOptions(IReviewQueries queries, TimeProvider clock)
{
    public async Task<Result<ReviewOptions>> ExecuteAsync(Actor actor, Guid customerFileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var facts = await queries.GetFactsAsync(customerFileId, actor.UserId, cancellationToken);
        if (facts is null)
        {
            return new CustomerFileNotFound();
        }

        // After the facts: a review that started in between gives none, and the command would refuse anyway.
        var comparison = await queries.GetComparisonAsync(customerFileId, cancellationToken);
        var now = clock.GetUtcNow();
        return new ReviewOptions
        {
            Option = ReviewRule.Evaluate(facts.Status, facts.Version, facts.NextReviewOn, comparison?.Newest?.NewHits.Count ?? 0, facts.Version, actor, now),
            DaysUntilDue = facts.Status == CustomerFileStatus.Approved ? ReviewRule.DaysUntil(facts.NextReviewOn!.Value, now) : null,
            LeavesItToAnotherReviewer = ReviewRule.LeavesItToAnotherReviewer(facts.Tier, facts.HasConfirmedPep, actor),
            Current = facts.Current,
            Comparison = comparison,
        };
    }
}

public sealed class ReviewOptions
{
    public required ReviewOption Option { get; init; }

    /// <summary>Only for an approved file. Zero is today in UTC, and below zero it is overdue.</summary>
    public required int? DaysUntilDue { get; init; }

    public required bool LeavesItToAnotherReviewer { get; init; }

    public required CurrentReview? Current { get; init; }

    /// <summary>Only for an approved file.</summary>
    public required ListComparison? Comparison { get; init; }
}
