using VeriTier.Application.Audit;
using VeriTier.Application.CustomerFiles;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Retention;

namespace VeriTier.Application.Retention;

public sealed class EraseDueInput
{
    /// <summary>The <c>next</c> of the answer before. Null starts a run.</summary>
    public string? After { get; init; }
}

/// <param name="Erased">By this request. Somebody else can erase the same files at the same moment.</param>
/// <param name="Refused">Files that do not agree with the audit trail. They stay due, so a run ends when there is no next cursor.</param>
/// <param name="Next">Null at the end of the run.</param>
/// <param name="Left">Read from the database at the end, with the refused ones.</param>
/// <param name="IsCleanupPending">PostgreSQL still has dead copies of what was erased. The next request tries it again.</param>
public sealed record ErasureProgress(int Erased, IReadOnlyList<Guid> Refused, string? Next, int Left, bool IsCleanupPending);

public sealed class EraseOnRequestInput
{
    /// <summary>The version the caller saw.</summary>
    public int? Version { get; init; }
}

/// <summary>
/// The only use case that deletes (ADR-0022). Before a file is erased, the steps of the audit check compare it with the trail: an
/// erasure would remove the proof of a change. Each file has its own commit.
/// </summary>
public sealed class EraseCustomerFiles(
    IErasureRepository erasures,
    IRetentionQueries queries,
    IAuditSnapshotSource source,
    IUnitOfWork unitOfWork,
    IErasedDataCleaner cleaner,
    TimeProvider clock)
{
    /// <summary>Measured in ADR-0022.</summary>
    public const int FilesPerRequest = 25;

    public const string AfterField = "after";

    /// <summary>The next files whose period is over.</summary>
    public async Task<Result<ErasureProgress>> EraseDueAsync(Actor actor, EraseDueInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        if (!actor.Roles.Contains(Role.Admin))
        {
            return new NotAdmin();
        }

        var after = input.After is null ? null : TimeCursor.Parse(input.After);
        if (input.After is not null && after is null)
        {
            return new InvalidFields(AfterField, FieldCodes.Invalid);
        }

        var due = await queries.ListDueAsync(clock.GetUtcNow(), after, FilesPerRequest, cancellationToken);
        var erased = 0;
        var refused = new List<Guid>();
        try
        {
            foreach (var file in due)
            {
                switch ((await EraseAsync(actor, file.Id, null, cancellationToken)).Failure)
                {
                    case null: erased++; break;
                    case TrailMismatch: refused.Add(file.Id); break;
                    // It changed since the list was read, so it is not due any more or somebody else erased it.
                    default: break;
                }
            }
        }
        finally
        {
            // Also when the caller left: what was erased is erased.
            await cleaner.CleanIfPendingAsync(erased > 0);
        }

        return new ErasureProgress(
            erased,
            refused,
            due.Count == FilesPerRequest ? new TimeCursor(due[^1].UpdatedAt, due[^1].Id).ToString() : null,
            await queries.CountDueAsync(clock.GetUtcNow(), cancellationToken),
            await cleaner.IsPendingAsync(cancellationToken));
    }

    /// <summary>A draft, because the customer asked for it.</summary>
    public async Task<Result<FileErasure>> EraseOnRequestAsync(
        Actor actor, Guid id, EraseOnRequestInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        if (input.Version is not { } version)
        {
            return new InvalidFields(ValidatedInput.VersionField, FieldCodes.Required);
        }

        var result = await EraseAsync(actor, id, version, cancellationToken);
        if (result.Failure is null)
        {
            await cleaner.CleanIfPendingAsync(hasErased: true);
        }

        return result;
    }

    /// <param name="requestedVersion">Null when the period is over.</param>
    private async Task<Result<FileErasure>> EraseAsync(Actor actor, Guid id, int? requestedVersion, CancellationToken cancellationToken)
    {
        // The aggregate comes later: a value that cannot be read would end its query, and the check finds it without loading it.
        var snapshot = await source.ReadFileAsync(id, cancellationToken);
        if (snapshot.Entries.Count == 0 && snapshot.Files.Count == 0)
        {
            return new CustomerFileNotFound();
        }

        var now = clock.GetUtcNow();
        if (snapshot.Files is [var stored]
            && ErasureRule.Evaluate(stored.Status, stored.UpdatedAt, requestedVersion is not null, actor, now).Failure is { } refusal)
        {
            return refusal;
        }

        if (AuditCheck.Run(snapshot, null, cancellationToken).Failures.Count > 0)
        {
            return new TrailMismatch();
        }

        var file = await erasures.FindAsync(id, cancellationToken) ?? throw new InvalidOperationException("The customer file was not found.");
        if (requestedVersion is not null && file.Version != requestedVersion)
        {
            return new StaleVersion();
        }

        var before = file.Status.ToString();
        var rows = new ErasedRows(
            snapshot.Assessments.Count, [.. snapshot.Cases.Select(item => item.Id)], snapshot.Decisions.Count, snapshot.Reviews.Count,
            snapshot.Comparisons.Count);
        var result = FileErasure.Erase(file, rows, requestedVersion is not null, actor, now);
        if (result.Failure is not null)
        {
            return result.Failure;
        }

        await erasures.RemoveRowsAsync(id, cancellationToken);
        erasures.Add(result.Value);
        var fact = new AuditFact(
            now, actor, AuditAction.CustomerFileErased, nameof(CustomerFile), id, before, file.Status.ToString(),
            EvidenceHash: ErasureEvidence.ComputeHash(result.Value));
        // Every commit on a file or a case of it writes an entry, so no new one means that the checked rows are still the rows.
        Guid[] subjects = [id, .. rows.CaseIds];
        return await unitOfWork.CommitIfAsync(
            token => erasures.IsLastEntryAsync(subjects, snapshot.Entries[^1].Sequence, token), fact, cancellationToken) switch
        {
            CommitOutcome.Saved => result,
            CommitOutcome.ConditionNotMet or CommitOutcome.StaleVersion => new StaleVersion(),
            var outcome => throw new InvalidOperationException($"Unknown commit outcome {outcome}."),
        };
    }
}
