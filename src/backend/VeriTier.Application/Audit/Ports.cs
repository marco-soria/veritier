using VeriTier.Domain.Audit;

namespace VeriTier.Application.Audit;

public interface IAuditSnapshotSource
{
    /// <summary>
    /// Everything that the check compares, from one moment of the database (ADR-0018). It loads aggregates without tracking,
    /// for <see cref="CheckAuditTrail"/> alone, and no personal value of a file. An unreadable value does not make it fail.
    /// </summary>
    Task<AuditSnapshot> ReadAsync(CancellationToken cancellationToken);

    /// <summary>Only the rows of this file, and the entries about it and its cases (ADR-0022).</summary>
    Task<AuditSnapshot> ReadFileAsync(Guid customerFileId, CancellationToken cancellationToken);
}

public interface IAuditQueries
{
    /// <summary>
    /// The entries of a file and of the cases that name it, oldest first, after <paramref name="after"/>. Null when there is no
    /// such file.
    /// </summary>
    Task<IReadOnlyList<StoredAuditEntry>?> ListOfFileAsync(Guid customerFileId, long after, int count, CancellationToken cancellationToken);

    /// <summary>The whole trail, newest first, before <paramref name="before"/>. Null starts at the end.</summary>
    Task<IReadOnlyList<StoredAuditEntry>> ListAsync(long? before, int count, CancellationToken cancellationToken);
}
