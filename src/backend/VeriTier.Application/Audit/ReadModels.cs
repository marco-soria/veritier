using VeriTier.Application.Cases;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Application.Audit;

/// <summary>Who wrote an entry, from the view of the person who reads it. Never a user id.</summary>
public enum AuditAuthor
{
    You,
    SomebodyElse,
    System,
}

public sealed class AuditEntryItem
{
    // The names that this release writes. Anything else in the database is not repeated: it could be any text.
    private static readonly HashSet<string> _states =
        [.. Enum.GetNames<CustomerFileStatus>(), .. Enum.GetNames<ReviewCaseStatus>(), "Published"];

    private static readonly HashSet<string> _roles = [.. Enum.GetNames<Role>()];

    public static IReadOnlyCollection<string> KnownStates => _states;

    public required long Sequence { get; init; }

    public required DateTimeOffset Time { get; init; }

    public required string By { get; init; }

    /// <summary>The roles that the person had then.</summary>
    public required IReadOnlyList<string> Roles { get; init; }

    /// <summary>Null when this release does not know it.</summary>
    public required string? Action { get; init; }

    public required string? StateBefore { get; init; }

    public required string? StateAfter { get; init; }

    public required int? ListVersion { get; init; }

    public required int? PolicyVersion { get; init; }

    /// <summary>
    /// In lowercase hexadecimal, and only in the whole trail. It covers the user id of the person: next to the other fields,
    /// it would confirm a guess of who "somebody else" is.
    /// </summary>
    public required string? Hash { get; init; }

    /// <summary>Null for something that this release does not know.</summary>
    public required string? Subject { get; init; }

    public required Guid SubjectId { get; init; }

    public static AuditEntryItem From(StoredAuditEntry entry, Guid userId, bool withHash)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new AuditEntryItem
        {
            Sequence = entry.Sequence,
            Time = entry.Time,
            By = (entry.ActorId == userId ? AuditAuthor.You
                : entry.ActorId == OpenMissingCase.SystemUser.UserId ? AuditAuthor.System
                : AuditAuthor.SomebodyElse).ToString(),
            Roles = [.. entry.ActorRoles.Split(',').Where(_roles.Contains)],
            Action = entry.KnownAction?.ToString(),
            StateBefore = Known(entry.StateBefore),
            StateAfter = Known(entry.StateAfter),
            ListVersion = entry.ListVersion,
            PolicyVersion = entry.PolicyVersion,
            Hash = withHash ? Convert.ToHexStringLower(entry.Hash) : null,
            Subject = entry.Subject?.ToString(),
            SubjectId = entry.EntityId,
        };
    }

    private static string? Known(string? state) => state is not null && _states.Contains(state) ? state : null;
}

/// <param name="items">Each with its place in the trail.</param>
/// <param name="next">Null on the last page.</param>
public sealed class AuditEntryPage(IReadOnlyList<AuditEntryItem> items, long? next)
{
    public const int Size = 50;

    public IReadOnlyList<AuditEntryItem> Items { get; } = items;

    public long? Next { get; } = next;

    /// <param name="entries">One more than a page when there is another.</param>
    internal static AuditEntryPage From(IReadOnlyList<StoredAuditEntry> entries, Actor actor, bool withHash) => new(
        [.. entries.Take(Size).Select(entry => AuditEntryItem.From(entry, actor.UserId, withHash))],
        entries.Count > Size ? entries[Size - 1].Sequence : null);
}

public sealed class AuditCheckReport
{
    /// <summary>The rest is only counted.</summary>
    public const int MaxFailures = 100;

    /// <summary>The moment of the snapshot, or shortly before.</summary>
    public required DateTimeOffset RanAt { get; init; }

    public required AuditCounts Counts { get; init; }

    public required IReadOnlyList<AuditGroupItem> Groups { get; init; }

    public required int FailureCount { get; init; }

    public required IReadOnlyList<AuditFailureItem> Failures { get; init; }

    /// <summary>Null while the trail is empty.</summary>
    public required AuditHeadItem? Head { get; init; }
}

public sealed record AuditCounts(int Entries, int Files, int Assessments, int Cases, int Decisions, int Reviews, int Comparisons, int Closures, int Erasures);

public sealed record AuditGroupItem(string Group, int Failures, int NotChecked);

public sealed record AuditFailureItem(string Group, string Code, long? Sequence, string? Subject, Guid? SubjectId);

/// <param name="Hash">In lowercase hexadecimal.</param>
public sealed record AuditHeadItem(long Sequence, string Hash);
