using VeriTier.Application.CustomerFiles;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Retention;

namespace VeriTier.Application.Retention;

/// <summary>What the caller sent. The reason is text, so that a bad one gets its own field code.</summary>
public sealed class CloseInput
{
    /// <summary>The version the caller saw.</summary>
    public int? Version { get; init; }

    public string? Reason { get; init; }
}

/// <summary>Adds closings. They are saved by <see cref="IUnitOfWork"/> and never change; only an erasure removes them.</summary>
public interface IClosureRepository
{
    void Add(FileClosure closure);
}

/// <summary>Ends the relationship with a customer (ADR-0022). Domain says whether the user can.</summary>
public sealed class CloseCustomerFile(
    ICustomerFileRepository files, IClosureRepository closures, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public async Task<Result<CustomerFileDetails>> ExecuteAsync(
        Actor actor, Guid id, CloseInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<FieldError>();
        if (input.Version is null)
        {
            errors.Add(new FieldError(ValidatedInput.VersionField, FieldCodes.Required));
        }

        var reason = ClosedList.Parse<ClosureReason>(FileClosure.ReasonField, input.Reason);
        if (reason.Failure is InvalidFields invalid)
        {
            errors.AddRange(invalid.Errors);
        }

        if (errors.Count > 0)
        {
            return new InvalidFields(errors);
        }

        var file = await files.FindAsync(id, cancellationToken);
        if (file is null)
        {
            return new CustomerFileNotFound();
        }

        var now = clock.GetUtcNow();
        var before = file.Status.ToString();
        var closed = FileClosure.Close(Guid.CreateVersion7(now), file, input.Version!.Value, reason.Value, actor, now);
        if (closed.Failure is not null)
        {
            return closed.Failure;
        }

        closures.Add(closed.Value);
        var fact = new AuditFact(
            now, actor, AuditAction.CustomerFileClosed, nameof(CustomerFile), id, before, file.Status.ToString(),
            EvidenceHash: ClosureEvidence.ComputeHash(closed.Value));
        return await files.CommitAsync(unitOfWork, file, fact, cancellationToken);
    }
}
