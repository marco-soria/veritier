using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Domain.Retention;

// Stored and sent by name: renaming a member needs a data migration.
/// <summary>A closed list, because free text can hold personal data. Every one is possible in every state that can be closed.</summary>
public enum ClosureReason
{
    CustomerRequest,

    /// <summary>The customer never answered.</summary>
    NoAnswer,
    EndedByUs,
}

/// <summary>The end of the relationship with a customer. It is final, and the period until the erasure starts with it (ADR-0022).</summary>
public sealed class FileClosure
{
    /// <summary>The name that the caller uses in the request body.</summary>
    public const string ReasonField = "reason";

    private FileClosure()
    {
    }

    /// <summary>No answer and no audit entry has it: the evidence covers it, so nobody can find the reason by trying.</summary>
    public Guid Id { get; private init; }

    public Guid CustomerFileId { get; private init; }

    public ClosureReason Reason { get; private init; }

    public Guid ClosedBy { get; private init; }

    public DateTimeOffset ClosedAt { get; private init; }

    /// <summary>The states that a relationship can end in. A draft and a submitted file have none yet, and a rejected one never will.</summary>
    public static bool CanEndFrom(CustomerFileStatus status) => status is
        CustomerFileStatus.Approved or CustomerFileStatus.InReview or CustomerFileStatus.InformationRequested;

    /// <summary>Closes the file, or says why not. The first check that fails is the answer.</summary>
    /// <param name="version">The one that the user saw.</param>
    public static Result<FileClosure> Close(
        Guid id, CustomerFile file, int version, ClosureReason reason, Actor actor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(actor);
        if (file.Version != version)
        {
            return new StaleVersion();
        }

        if (!CanEndFrom(file.Status))
        {
            return new NotClosable();
        }

        if (!actor.Roles.Overlaps([Role.Analyst, Role.Reviewer]))
        {
            return new ReadOnlyUser();
        }

        var closure = new FileClosure
        {
            Id = id,
            CustomerFileId = file.Id,
            Reason = reason,
            ClosedBy = actor.UserId,
            ClosedAt = StoredTime.Cut(now),
        };
        file.Close(closure);
        return closure;
    }
}
