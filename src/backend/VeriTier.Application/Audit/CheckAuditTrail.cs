using System.Buffers;
using System.Security.Cryptography;
using VeriTier.Domain;
using VeriTier.Domain.Audit;

namespace VeriTier.Application.Audit;

/// <summary>The head that somebody kept from an earlier check. Both fields or none.</summary>
public sealed class KeptHeadInput
{
    public const string SequenceField = "sequence";
    public const string HashField = "hash";

    private static readonly SearchValues<char> _hexadecimal = SearchValues.Create("0123456789abcdefABCDEF");

    public long? Sequence { get; init; }

    public string? Hash { get; init; }

    internal Result<AuditHead?> Parse()
    {
        if (Sequence is null && string.IsNullOrWhiteSpace(Hash))
        {
            return (AuditHead?)null;
        }

        var errors = new List<FieldError>();
        if (Sequence is null or < 1)
        {
            errors.Add(new FieldError(SequenceField, Sequence is null ? FieldCodes.Required : FieldCodes.Invalid));
        }

        var hash = Hash?.Trim() ?? string.Empty;
        if (hash.Length != SHA256.HashSizeInBytes * 2 || hash.AsSpan().ContainsAnyExcept(_hexadecimal))
        {
            errors.Add(new FieldError(HashField, hash.Length == 0 ? FieldCodes.Required : FieldCodes.Invalid));
        }

        return errors.Count > 0 ? new InvalidFields(errors) : new AuditHead(Sequence!.Value, Digest.From(Convert.FromHexString(hash)));
    }
}

/// <summary>Lets one check run at a time in this process. A singleton.</summary>
public sealed class AuditCheckGate
{
    private int _isTaken;

    internal bool TryEnter() => Interlocked.Exchange(ref _isTaken, 1) == 0;

    internal void Leave() => Volatile.Write(ref _isTaken, 0);
}

/// <summary>
/// Compares the audit trail with the rest of the database, in one snapshot (ADR-0018). With <c>decision-options</c> the only
/// query that loads aggregates. It writes nothing, not even that it ran.
/// </summary>
public sealed class CheckAuditTrail(IAuditSnapshotSource source, AuditCheckGate gate, TimeProvider clock)
{
    /// <param name="input">Null checks without a kept head.</param>
    public async Task<Result<AuditCheckReport>> ExecuteAsync(KeptHeadInput? input, CancellationToken cancellationToken)
    {
        var kept = (input ?? new KeptHeadInput()).Parse();
        if (kept.Failure is not null)
        {
            return kept.Failure;
        }

        if (!gate.TryEnter())
        {
            return new CheckRunning();
        }

        try
        {
            var ranAt = StoredTime.Cut(clock.GetUtcNow());
            var data = await source.ReadAsync(cancellationToken);
            return Report(ranAt, data, AuditCheck.Run(data, kept.Value, cancellationToken));
        }
        finally
        {
            gate.Leave();
        }
    }

    private static AuditCheckReport Report(DateTimeOffset ranAt, AuditSnapshot data, AuditCheckResult result)
    {
        return new AuditCheckReport
        {
            RanAt = ranAt,
            Counts = new AuditCounts(
                Count(data.Entries, AuditedRow.AuditEntry),
                Count(data.Files, AuditedRow.CustomerFile),
                Count(data.Assessments, AuditedRow.RiskAssessment),
                Count(data.Cases, AuditedRow.ReviewCase),
                Count(data.Decisions, AuditedRow.Decision),
                Count(data.Reviews, AuditedRow.Review),
                Count(data.Comparisons, AuditedRow.Comparison),
                Count(data.Closures, AuditedRow.Closure),
                Count(data.Erasures, AuditedRow.Erasure)),
            Groups = [.. result.Groups.Select(group => new AuditGroupItem(group.Group.ToString(), group.Failures, group.NotChecked))],
            FailureCount = result.Failures.Count,
            Failures =
            [
                // The kept head first, so that the limit never cuts what somebody asked about.
                .. result.Failures.OrderByDescending(failure => failure.Group == AuditCheckGroup.Head).Take(AuditCheckReport.MaxFailures).Select(failure => new AuditFailureItem(
                    failure.Group.ToString(), failure.Code, failure.Sequence, failure.Subject?.ToString(), failure.SubjectId)),
            ],
            Head = data.Entries is [.., var last] ? new AuditHeadItem(last.Sequence, last.Hash.ToString()) : null,
        };

        // With the rows that could not be read: they are there.
        int Count<T>(IReadOnlyList<T> read, AuditedRow row) =>
            read.Count + data.Unreadable.Count(item => item.Row == row && item.IsLeftOut);
    }
}
