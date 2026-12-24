using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Domain.Retention;

/// <summary>How many rows of each kind an erasure removes. Not the hits and findings: their number says something about the person.</summary>
public sealed record ErasedRows(int Assessments, IReadOnlyList<Guid> CaseIds, int Decisions, int Reviews, int Comparisons);

/// <summary>What is left of an erasure (ADR-0022): one for each erased file, without a value of the customer.</summary>
public sealed class FileErasure
{
    private readonly List<Guid> _caseIds = [];

    private FileErasure()
    {
    }

    public Guid CustomerFileId { get; private init; }

    public ErasureBasis Basis { get; private init; }

    /// <summary>The day of the last change before the erasure, in UTC. The period ran from it.</summary>
    public DateOnly StartedOn { get; private init; }

    /// <summary>Of <see cref="RetentionPolicy"/>.</summary>
    public int PolicyVersion { get; private init; }

    public Guid ErasedBy { get; private init; }

    public DateTimeOffset ErasedAt { get; private init; }

    public int Assessments { get; private init; }

    public int Decisions { get; private init; }

    public int Reviews { get; private init; }

    public int Comparisons { get; private init; }

    /// <summary>The cases that were removed, in order: their audit entries do not name the file.</summary>
    public IReadOnlyList<Guid> CaseIds => _caseIds;

    /// <summary>Empties the file, or says why not. Removing the rows is the work of the caller.</summary>
    public static Result<FileErasure> Erase(CustomerFile file, ErasedRows rows, bool onRequest, Actor actor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(actor);
        var basis = ErasureRule.Evaluate(file.Status, file.UpdatedAt, onRequest, actor, now);
        if (basis.Failure is not null)
        {
            return basis.Failure;
        }

        var erasure = new FileErasure
        {
            CustomerFileId = file.Id,
            Basis = basis.Value,
            StartedOn = ErasureRule.DayOf(file.UpdatedAt),
            PolicyVersion = RetentionPolicy.Version,
            ErasedBy = actor.UserId,
            ErasedAt = StoredTime.Cut(now),
            Assessments = rows.Assessments,
            Decisions = rows.Decisions,
            Reviews = rows.Reviews,
            Comparisons = rows.Comparisons,
        };
        erasure._caseIds.AddRange(rows.CaseIds.Order());
        file.Erase(erasure);
        return erasure;
    }
}
