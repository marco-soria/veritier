using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace VeriTier.Domain.Audit;

public enum AuditAction
{
    CustomerFileCreated,
    CustomerFileEdited,
    ScreeningListPublished,
    CustomerFileSubmitted,
    ReviewCaseOpened,
    ReviewCaseStarted,
    ReviewCaseFinished,
    CustomerFileApproved,
    CustomerFileRejected,
    InformationRequested,
}

#pragma warning disable CA1819 // The bytes as PostgreSQL stores them.
/// <summary>What happened, before it has a place in the chain. It never holds personal values.</summary>
/// <param name="ListVersion">The number of the screening list version that the action used.</param>
/// <param name="PolicyVersion">The version of the risk policy that the action used.</param>
/// <param name="EvidenceHash">The hash of what the action saved elsewhere, as in <c>AssessmentEvidence</c> (ADR-0014), <c>ReviewCaseEvidence</c> (ADR-0016) and <c>DecisionEvidence</c> (ADR-0017).</param>
public sealed record AuditFact(
    DateTimeOffset Time,
    Actor Actor,
    AuditAction Action,
    string EntityType,
    Guid EntityId,
    string? StateBefore,
    string? StateAfter,
    int? ListVersion = null,
    int? PolicyVersion = null,
    byte[]? EvidenceHash = null);

/// <summary>All that the next entry needs from the last one. A newer release may have written the rest (ADR-0010).</summary>
public sealed record AuditLink(long Sequence, byte[] Hash);
#pragma warning restore CA1819

/// <summary>One link of the audit chain (ADR-0004, ADR-0010). Entries are only ever added.</summary>
public sealed class AuditEntry
{
    /// <summary>The format of every new entry. A new field needs a new one (ADR-0010).</summary>
    public const int CurrentFormat = 2;

    private AuditEntry()
    {
    }

    /// <summary>Starts at 1 and has no gaps.</summary>
    public long Sequence { get; private init; }

    /// <summary>1 for the entries from before the last three fields existed, and for those that an older release writes.</summary>
    public int Format { get; private init; }

    public DateTimeOffset Time { get; private init; }

    public Guid ActorId { get; private init; }

    /// <summary>Role names in the order <see cref="Role"/> declares them, separated by commas.</summary>
    public string ActorRoles { get; private init; } = null!;

    public AuditAction Action { get; private init; }

    public string EntityType { get; private init; } = null!;

    public Guid EntityId { get; private init; }

    public string? StateBefore { get; private init; }

    public string? StateAfter { get; private init; }

    public int? ListVersion { get; private init; }

    public int? PolicyVersion { get; private init; }

#pragma warning disable CA1819 // The bytes as PostgreSQL stores them.
    public byte[]? EvidenceHash { get; private init; }

    /// <summary>The hash of the entry before; 32 zero bytes in the first entry.</summary>
    public byte[] PreviousHash { get; private init; } = null!;

    public byte[] Hash { get; private set; } = null!;
#pragma warning restore CA1819

    public static AuditEntry Append(AuditLink? last, AuditFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        var entry = new AuditEntry
        {
            Sequence = (last?.Sequence ?? 0) + 1,
            Format = CurrentFormat,
            Time = StoredTime.Cut(fact.Time),
            ActorId = fact.Actor.UserId,
            ActorRoles = string.Join(',', fact.Actor.Roles.Order()),
            Action = fact.Action,
            EntityType = fact.EntityType,
            EntityId = fact.EntityId,
            StateBefore = fact.StateBefore,
            StateAfter = fact.StateAfter,
            ListVersion = fact.ListVersion,
            PolicyVersion = fact.PolicyVersion,
            EvidenceHash = fact.EvidenceHash,
            PreviousHash = last?.Hash ?? new byte[SHA256.HashSizeInBytes],
        };
        entry.Hash = entry.ComputeHash();
        return entry;
    }

    /// <summary>The fields of format 1, and after them the ones that format 2 added.</summary>
    public string ToCanonicalForm()
    {
        List<string?> fields =
        [
            Sequence.ToString(CultureInfo.InvariantCulture),
            CanonicalForm.Time(Time),
            ActorId.ToString("D"),
            ActorRoles,
            Action.ToString(),
            EntityType,
            EntityId.ToString("D"),
            StateBefore,
            StateAfter,
            Convert.ToHexStringLower(PreviousHash),
        ];
        // An entry of format 1 has none of the new fields. One that was given to it later must not pass unseen.
        if (Format != 1 || ListVersion is not null || PolicyVersion is not null || EvidenceHash is not null)
        {
            fields.AddRange(
            [
                ListVersion?.ToString(CultureInfo.InvariantCulture),
                PolicyVersion?.ToString(CultureInfo.InvariantCulture),
                EvidenceHash is null ? null : Convert.ToHexStringLower(EvidenceHash),
            ]);
        }

        return CanonicalForm.Write(string.Create(CultureInfo.InvariantCulture, $"veritier-audit-v{Format}"), [.. fields]);
    }

    /// <summary>From the fields, not from <see cref="Hash"/>: a stored entry is intact when both agree.</summary>
    public byte[] ComputeHash() => SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalForm()));
}
