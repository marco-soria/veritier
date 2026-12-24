namespace VeriTier.Domain;

/// <summary>A value, or an expected failure. Bugs and infrastructure faults throw instead.</summary>
/// <remarks>Not a record, so <c>ToString()</c> never prints the value.</remarks>
public sealed class Result<T>
{
    private readonly T? _value;

    private Result(T? value, Failure? failure)
    {
        _value = value;
        Failure = failure;
    }

    public Failure? Failure { get; }

    public T Value => Failure is null ? _value! : throw new InvalidOperationException("A failed result has no value.");

#pragma warning disable CA2225 // The conversions are the only way to make a result, so named alternatives would add a second one.
    public static implicit operator Result<T>(T value) => new(value, null);

    public static implicit operator Result<T>(Failure failure) => new(default, failure);
#pragma warning restore CA2225
}

/// <summary>Holds codes and ids only, never a submitted value.</summary>
public abstract record Failure;

public sealed record InvalidFields(IReadOnlyList<FieldError> Errors) : Failure
{
    public InvalidFields(string field, string code)
        : this([new FieldError(field, code)])
    {
    }
}

public sealed record CustomerFileNotFound : Failure;

/// <summary>Somebody changed the customer file or the case since the caller read it.</summary>
public sealed record StaleVersion : Failure;

/// <summary>The customer file is not a draft, waiting for information or in review, so it cannot be edited or submitted.</summary>
public sealed record NotADraft : Failure;

/// <summary>Nobody can be screened before a list is published.</summary>
public sealed record NoScreeningList : Failure;

/// <summary>There is no such customer file, or it is a draft.</summary>
public sealed record AssessmentNotFound : Failure;

/// <summary>There is no such case, or the customer file has none.</summary>
public sealed record CaseNotFound : Failure;

/// <summary>Only an open case can be started.</summary>
public sealed record CaseNotOpen : Failure;

/// <summary>Only a case in progress can be finished.</summary>
public sealed record CaseNotInProgress : Failure;

/// <summary>Only a submitted customer file can get a decision.</summary>
public sealed record NotSubmitted : Failure;

/// <summary>Only an approved customer file can be reviewed.</summary>
public sealed record NotApproved : Failure;

/// <summary>Only a file that is approved, in review or waiting for information can be closed.</summary>
public sealed record NotClosable : Failure;

/// <summary>The file has no period, its period is not over, or it is not a draft that somebody asked to erase.</summary>
public sealed record NotErasable : Failure;

/// <summary>Not an admin.</summary>
public sealed record NotAdmin : Failure;

/// <summary>The rows of the customer file and the audit trail do not agree, so nothing of it was erased (ADR-0022).</summary>
public sealed record TrailMismatch : Failure;

/// <summary>The newest assessment needs a case, and it is open, in progress or missing.</summary>
public sealed record CaseNotFinished : Failure;

/// <summary>Neither an analyst nor a reviewer.</summary>
public sealed record ReadOnlyUser : Failure;

/// <summary>The user created, edited or submitted the customer file, or started a review of it.</summary>
public sealed record PreparedByYou : Failure;

/// <summary>The user started or finished a case of the customer file, of any submission.</summary>
public sealed record WorkedByYou : Failure;

/// <summary>The tier is Enhanced or the case was escalated.</summary>
public sealed record NeedsReviewer : Failure;

/// <summary>A confirmed sanctions match leaves only the rejection.</summary>
public sealed record SanctionsMatch : Failure;

public sealed record DuplicateDocument(Guid ExistingId) : Failure;

public sealed record ScreeningListNotFound : Failure;

public sealed record EditionAlreadyPublished(Guid ExistingId) : Failure;

/// <summary>The source offers another edition than the one that the caller saw.</summary>
public sealed record EditionChanged : Failure;

/// <summary>Another list version is active than the one that the caller saw.</summary>
public sealed record ListChanged : Failure;

/// <summary>Another check of the audit trail is running.</summary>
public sealed record CheckRunning : Failure;

public sealed record FieldError(string Field, string Code);

/// <summary>What is wrong with a field. The SPA owns the wording.</summary>
public static class FieldCodes
{
    public const string Required = "required";
    public const string Invalid = "invalid";
    public const string TooShort = "too_short";
    public const string TooLong = "too_long";
    public const string UnderAge = "under_age";
    public const string OverAge = "over_age";

    /// <summary>The reason says that a value is different, and the screening found it the same.</summary>
    public const string SameValue = "same_value";

    /// <summary>The reason says that a value is different, and the list entry does not have it.</summary>
    public const string NotOnTheList = "not_on_the_list";
}
