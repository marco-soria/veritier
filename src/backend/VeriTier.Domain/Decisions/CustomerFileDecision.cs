using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Domain.Decisions;

// Stored and sent by name: renaming a member needs a data migration.

public enum DecisionKind
{
    Approve,
    Reject,

    /// <summary>Sends the file back to be corrected and submitted again.</summary>
    RequestInformation,
}

/// <summary>A closed list, because free text can hold personal data. <see cref="DecisionRule"/> says which belong to each kind.</summary>
public enum DecisionReason
{
    ConfirmedSanctionsMatch,
    RiskTooHigh,
    InformationNotReliable,

    // What has to be checked.
    Identity,
    Document,
    Residence,
    OccupationAndFunds,
}

/// <summary>What somebody decided on a customer file, based on one assessment. It never changes.</summary>
public sealed class CustomerFileDecision
{
    /// <summary>The names that the caller uses in the request body.</summary>
    public const string ReasonField = "reason";
    public const string StatementField = "statement";

    private CustomerFileDecision()
    {
    }

    public Guid Id { get; private init; }

    public Guid CustomerFileId { get; private init; }

    public Guid RiskAssessmentId { get; private init; }

    public DecisionKind Kind { get; private init; }

    /// <summary>Null in an approval.</summary>
    public DecisionReason? Reason { get; private init; }

    /// <summary>The decider states that the hits with an unclear finding are other people. Only for an approval.</summary>
    public bool Statement { get; private init; }

    public Guid DecidedBy { get; private init; }

    public DateTimeOffset DecidedAt { get; private init; }

    /// <summary>Only for an approval.</summary>
    public DateOnly? NextReviewOn { get; private init; }

    /// <summary>Decides on the file when <see cref="DecisionRule"/> lets the user, and changes the file.</summary>
    /// <param name="version">The one that the user saw.</param>
    public static Result<CustomerFileDecision> Decide(
        Guid id,
        DecisionBasis basis,
        int version,
        DecisionKind kind,
        DecisionReason? reason,
        bool statement,
        Actor actor,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(actor);
        var option = DecisionRule.Evaluate(basis, version, actor, now).Single(option => option.Kind == kind);
        if (option.Refusal is not null)
        {
            return option.Refusal;
        }

        var errors = new List<FieldError>();
        if (reason is null ? option.Reasons.Count > 0 : !option.Reasons.Contains(reason.Value))
        {
            errors.Add(new FieldError(ReasonField, reason is null ? FieldCodes.Required : FieldCodes.Invalid));
        }

        if (statement != option.NeedsStatement)
        {
            errors.Add(new FieldError(StatementField, statement ? FieldCodes.Invalid : FieldCodes.Required));
        }

        if (errors.Count > 0)
        {
            return new InvalidFields(errors);
        }

        var decision = new CustomerFileDecision
        {
            Id = id,
            CustomerFileId = basis.File.Id,
            RiskAssessmentId = basis.Assessment!.Id,
            Kind = kind,
            Reason = reason,
            Statement = statement,
            DecidedBy = actor.UserId,
            DecidedAt = StoredTime.Cut(now),
            NextReviewOn = option.NextReviewOn,
        };
        basis.File.Decide(decision);
        return decision;
    }

    /// <summary>The state that a decision of this kind gives the file.</summary>
    public static CustomerFileStatus StatusAfter(DecisionKind kind) => kind switch
    {
        DecisionKind.Approve => CustomerFileStatus.Approved,
        DecisionKind.Reject => CustomerFileStatus.Rejected,
        DecisionKind.RequestInformation => CustomerFileStatus.InformationRequested,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
