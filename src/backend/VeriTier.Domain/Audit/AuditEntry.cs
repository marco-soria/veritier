using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace VeriTier.Domain.Audit;

public enum AuditAction
{
    CustomerFileCreated,
    CustomerFileEdited,
    ScreeningListPublished,
}

/// <summary>What happened, before it has a place in the chain. It never holds personal values.</summary>
public sealed record AuditFact(
    DateTimeOffset Time,
    Actor Actor,
    AuditAction Action,
    string EntityType,
    Guid EntityId,
    string? StateBefore,
    string? StateAfter);

#pragma warning disable CA1819 // The bytes as PostgreSQL stores them.
/// <summary>All that the next entry needs from the last one. A newer release may have written the rest (ADR-0010).</summary>
public sealed record AuditLink(long Sequence, byte[] Hash);
#pragma warning restore CA1819

/// <summary>One link of the audit chain (ADR-0004, ADR-0010). Entries are only ever added.</summary>
public sealed class AuditEntry
{
    /// <summary>The first line of the canonical form. A new field needs a new version.</summary>
    private const string Format = "veritier-audit-v1";

    private AuditEntry()
    {
    }

    /// <summary>Starts at 1 and has no gaps.</summary>
    public long Sequence { get; private init; }

    public DateTimeOffset Time { get; private init; }

    public Guid ActorId { get; private init; }

    /// <summary>Role names in the order <see cref="Role"/> declares them, separated by commas.</summary>
    public string ActorRoles { get; private init; } = null!;

    public AuditAction Action { get; private init; }

    public string EntityType { get; private init; } = null!;

    public Guid EntityId { get; private init; }

    public string? StateBefore { get; private init; }

    public string? StateAfter { get; private init; }

#pragma warning disable CA1819 // The bytes as PostgreSQL stores them.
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
            Time = StoredTime.Cut(fact.Time),
            ActorId = fact.Actor.UserId,
            ActorRoles = string.Join(',', fact.Actor.Roles.Order()),
            Action = fact.Action,
            EntityType = fact.EntityType,
            EntityId = fact.EntityId,
            StateBefore = fact.StateBefore,
            StateAfter = fact.StateAfter,
            PreviousHash = last?.Hash ?? new byte[SHA256.HashSizeInBytes],
        };
        entry.Hash = entry.ComputeHash();
        return entry;
    }

    public string ToCanonicalForm() => CanonicalForm.Write(
        Format,
        Sequence.ToString(CultureInfo.InvariantCulture),
        Time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture),
        ActorId.ToString("D"),
        ActorRoles,
        Action.ToString(),
        EntityType,
        EntityId.ToString("D"),
        StateBefore,
        StateAfter,
        Convert.ToHexStringLower(PreviousHash));

    /// <summary>From the fields, not from <see cref="Hash"/>: a stored entry is intact when both agree.</summary>
    public byte[] ComputeHash() => SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalForm()));
}
