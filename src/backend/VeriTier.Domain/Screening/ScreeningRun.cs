using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Domain.Screening;

/// <summary>
/// The result of comparing one file with one list version. It keeps references and never a name: a read finds the names in
/// the list version, which does not change (ADR-0013).
/// </summary>
public sealed class ScreeningRun
{
    private readonly List<ScreeningRunHit> _hits = [];

    private ScreeningRun()
    {
    }

    public Guid Id { get; private init; }

    public Guid CustomerFileId { get; private init; }

    public Guid ScreeningListId { get; private init; }

    /// <summary>The number of the list version, as people and the audit trail name it.</summary>
    public int ListNumber { get; private init; }

    /// <summary><see cref="NameMatching.RuleVersion"/> at the time of the run.</summary>
    public int RuleVersion { get; private init; }

    public decimal Threshold { get; private init; }

    public DateTimeOffset RanAt { get; private init; }

    public IReadOnlyCollection<ScreeningRunHit> Hits => _hits;

    public static ScreeningRun Screen(Guid id, CustomerFile file, ScreeningListVersion list, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(list);
        var run = new ScreeningRun
        {
            Id = id,
            CustomerFileId = file.Id,
            ScreeningListId = list.Id,
            ListNumber = list.Number,
            RuleVersion = NameMatching.RuleVersion,
            Threshold = list.Threshold,
            RanAt = StoredTime.Cut(now),
        };
        run._hits.AddRange(CustomerScreening.Screen(file.Person, list).Select(hit => new ScreeningRunHit
        {
            Reference = hit.Reference,
            NameIndex = hit.NameIndex,
            SortedText = hit.Score.SortedText,
            TokenAlignment = hit.Score.TokenAlignment,
            SameDateOfBirth = hit.SameDateOfBirth,
            SameNationality = hit.SameNationality,
        }));
        return run;
    }
}

public sealed class ScreeningRunHit
{
    public required string Reference { get; init; }

    /// <summary>0 for the entry's main name, then its other names from 1 on.</summary>
    public required int NameIndex { get; init; }

    public required decimal SortedText { get; init; }

    public required decimal TokenAlignment { get; init; }

    /// <summary>
    /// The whole normalized names are equal. The score does not say it: the token alignment is also 1 when one name only lacks
    /// a part. Two texts have a similarity of 1 only when they are equal.
    /// </summary>
    public bool SameName => SortedText == 1;

    public required bool SameDateOfBirth { get; init; }

    public required bool SameNationality { get; init; }

    public HitStrength Strength => ScreeningHit.StrengthOf(SameDateOfBirth, SameNationality);
}
