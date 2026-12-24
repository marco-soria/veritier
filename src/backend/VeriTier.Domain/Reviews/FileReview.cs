using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Domain.Reviews;

// Stored and sent by name: renaming a member needs a data migration.
/// <summary>A closed list, because free text can hold personal data. <see cref="ReviewRule"/> says which one is possible when.</summary>
public enum ReviewReason
{
    /// <summary>The date has come. From then on it is the only reason, unless there are new hits.</summary>
    Due,
    CircumstancesChanged,
    RequestedEarly,

    /// <summary>A comparison with a new list found new hits. While they are there it is the only reason (ADR-0021).</summary>
    NewScreeningList,
}

/// <summary>
/// The start of a periodic review: an approved file goes back to be checked and submitted again. It never changes, and there is
/// one for each assessment. Not a <c>ReviewCase</c>, which is the work on the hits of a submission.
/// </summary>
public sealed class FileReview
{
    /// <summary>The name that the caller uses in the request body.</summary>
    public const string ReasonField = "reason";

    private FileReview()
    {
    }

    public Guid Id { get; private init; }

    public Guid CustomerFileId { get; private init; }

    /// <summary>The one that is reviewed, which the approval was based on.</summary>
    public Guid RiskAssessmentId { get; private init; }

    public ReviewReason Reason { get; private init; }

    /// <summary>The next review date that the approval had given.</summary>
    public DateOnly DueOn { get; private init; }

    public Guid StartedBy { get; private init; }

    public DateTimeOffset StartedAt { get; private init; }

    /// <summary>Starts a review when <see cref="ReviewRule"/> lets the user, and changes the file.</summary>
    /// <param name="assessmentId">The newest assessment of the file.</param>
    /// <param name="newHits">Of the newest comparison of that assessment. 0 without one.</param>
    /// <param name="version">The one that the user saw.</param>
    public static Result<FileReview> Start(
        Guid id, CustomerFile file, Guid assessmentId, int newHits, int version, ReviewReason reason, Actor actor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(actor);
        var option = ReviewRule.Evaluate(file.Status, file.Version, file.NextReviewOn, newHits, version, actor, now);
        if (option.Refusal is not null)
        {
            return option.Refusal;
        }

        if (!option.Reasons.Contains(reason))
        {
            return new InvalidFields(ReasonField, FieldCodes.Invalid);
        }

        var review = new FileReview
        {
            Id = id,
            CustomerFileId = file.Id,
            RiskAssessmentId = assessmentId,
            Reason = reason,
            DueOn = file.NextReviewOn!.Value,
            StartedBy = actor.UserId,
            StartedAt = StoredTime.Cut(now),
        };
        file.StartReview(review, actor);
        return review;
    }
}
