using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Domain.Screening;

// Stored and sent by name: renaming a member needs a data migration.
/// <summary>What is new about a hit since the approval. It compares with the list version of the approval, never with the last run.</summary>
public enum HitNovelty
{
    /// <summary>A hit of the approval on an entry with the same content: a person judged it already.</summary>
    Known,

    /// <summary>The reference was not in the list version of the approval.</summary>
    NewEntry,

    /// <summary>The entry was there with other content, whether it was a hit or not.</summary>
    ChangedEntry,

    /// <summary>The entry was there with the same content and was no hit. Only another threshold or matching rule can do this.</summary>
    UnchangedEntry,
}

/// <summary>A hit of a comparison. A reference and never a name, as in <see cref="ScreeningRunHit"/>.</summary>
public sealed class ComparedHit
{
    public required string Reference { get; init; }

    /// <summary>0 for the entry's main name, then its other names from 1 on.</summary>
    public required int NameIndex { get; init; }

    public required decimal SortedText { get; init; }

    public required decimal TokenAlignment { get; init; }

    public required bool SameDateOfBirth { get; init; }

    public required bool SameNationality { get; init; }

    public required HitNovelty Novelty { get; init; }
}

/// <summary>
/// An approved file compared with a newer list version (ADR-0021). It never changes, and there is one for each assessment and
/// list version. It changes nothing in the file: a person starts the review.
/// </summary>
public sealed class FileComparison
{
    private readonly List<ComparedHit> _hits = [];

    private FileComparison()
    {
    }

    public Guid Id { get; private init; }

    public Guid CustomerFileId { get; private init; }

    /// <summary>The one that the approval was based on.</summary>
    public Guid RiskAssessmentId { get; private init; }

    public Guid ScreeningListId { get; private init; }

    /// <summary>The number of the list version, as people and the audit trail name it.</summary>
    public int ListNumber { get; private init; }

    /// <summary><see cref="NameMatching.RuleVersion"/> at that time.</summary>
    public int RuleVersion { get; private init; }

    public decimal Threshold { get; private init; }

    /// <summary>How many of the hits are not <see cref="HitNovelty.Known"/>.</summary>
    public int NewHits { get; private init; }

    public Guid ComparedBy { get; private init; }

    public DateTimeOffset ComparedAt { get; private init; }

    public IReadOnlyCollection<ComparedHit> Hits => _hits;

    /// <param name="approved">The newest assessment of the file, with its run and the list version of that run.</param>
    /// <exception cref="InvalidOperationException">
    /// The file is not approved, the assessment is of another file, or the list is not newer: the caller did not check it.
    /// </exception>
    public static FileComparison Compare(
        Guid id,
        CustomerFile file,
        (ScreeningRun Run, RiskAssessment Assessment, ScreeningListVersion List) approved,
        ScreeningListVersion list,
        Actor actor,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(actor);
        var (run, assessment, approvedList) = approved;
        if (file.Status != CustomerFileStatus.Approved)
        {
            throw new InvalidOperationException("The customer file is not approved.");
        }

        if (assessment.CustomerFileId != file.Id || assessment.ScreeningRunId != run.Id || run.ScreeningListId != approvedList.Id)
        {
            throw new InvalidOperationException("The assessment, its run and its list do not belong together.");
        }

        if (list.Number <= approvedList.Number)
        {
            throw new InvalidOperationException("The list version is not newer than the one of the approval.");
        }

        var before = approvedList.Entries.ToDictionary(entry => entry.Reference, StringComparer.Ordinal);
        var after = list.Entries.ToDictionary(entry => entry.Reference, StringComparer.Ordinal);
        var judged = run.Hits.Select(hit => hit.Reference).ToHashSet(StringComparer.Ordinal);
        ComparedHit[] hits =
        [
            .. CustomerScreening.Screen(file.Person, list).Select(hit => new ComparedHit
            {
                Reference = hit.Reference,
                NameIndex = hit.NameIndex,
                SortedText = hit.Score.SortedText,
                TokenAlignment = hit.Score.TokenAlignment,
                SameDateOfBirth = hit.SameDateOfBirth,
                SameNationality = hit.SameNationality,
                Novelty = NoveltyOf(before.GetValueOrDefault(hit.Reference), after[hit.Reference], judged.Contains(hit.Reference)),
            }),
        ];
        var comparison = new FileComparison
        {
            Id = id,
            CustomerFileId = file.Id,
            RiskAssessmentId = assessment.Id,
            ScreeningListId = list.Id,
            ListNumber = list.Number,
            RuleVersion = NameMatching.RuleVersion,
            Threshold = list.Threshold,
            NewHits = hits.Count(hit => hit.Novelty != HitNovelty.Known),
            ComparedBy = actor.UserId,
            ComparedAt = StoredTime.Cut(now),
        };
        comparison._hits.AddRange(hits);
        return comparison;
    }

    /// <param name="before">The entry in the list version of the approval. Null when it was not there.</param>
    /// <param name="wasHit">It was a hit of the approved assessment.</param>
    public static HitNovelty NoveltyOf(ScreeningEntry? before, ScreeningEntry now, bool wasHit)
    {
        ArgumentNullException.ThrowIfNull(now);
        return before is null ? HitNovelty.NewEntry
            : !now.HasContentOf(before) ? HitNovelty.ChangedEntry
            : wasHit ? HitNovelty.Known
            : HitNovelty.UnchangedEntry;
    }
}
