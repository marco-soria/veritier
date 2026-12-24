using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.Domain.Audit;

/// <summary>
/// An entry as the database has it, with the action as text: a newer release may have written one that this one does not
/// know, and its hash still verifies (ADR-0018).
/// </summary>
public sealed class StoredAuditEntry
{
    public required long Sequence { get; init; }

    public required int Format { get; init; }

    public required DateTimeOffset Time { get; init; }

    public required Guid ActorId { get; init; }

    public required string ActorRoles { get; init; }

    public required string Action { get; init; }

    public required string EntityType { get; init; }

    public required Guid EntityId { get; init; }

    public required string? StateBefore { get; init; }

    public required string? StateAfter { get; init; }

    public required int? ListVersion { get; init; }

    public required int? PolicyVersion { get; init; }

#pragma warning disable CA1819 // The bytes as PostgreSQL stores them.
    public required byte[]? EvidenceHash { get; init; }

    public required byte[] PreviousHash { get; init; }

    public required byte[] Hash { get; init; }
#pragma warning restore CA1819

    /// <summary>Null when this release does not know it.</summary>
    public AuditAction? KnownAction => AuditActions.Find(Action);

    /// <summary>Null for something that this release does not know. The text is not repeated: anybody could have written it.</summary>
    public AuditSubject? Subject => EntityType switch
    {
        nameof(CustomerFile) => AuditSubject.CustomerFile,
        nameof(ReviewCase) => AuditSubject.ReviewCase,
        nameof(ScreeningListVersion) => AuditSubject.ScreeningListVersion,
        _ => null,
    };

    public string ToCanonicalForm()
    {
        List<string?> fields =
        [
            Sequence.ToString(CultureInfo.InvariantCulture),
            CanonicalForm.Time(Time),
            ActorId.ToString("D"),
            ActorRoles,
            Action,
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

public static class AuditActions
{
    private static readonly Dictionary<string, AuditAction> _byName =
        Enum.GetValues<AuditAction>().ToDictionary(action => action.ToString(), StringComparer.Ordinal);

    /// <summary>By its exact name, or null.</summary>
    public static AuditAction? Find(string name) => _byName.TryGetValue(name, out var action) ? action : null;
}
