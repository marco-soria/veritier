using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Application.CustomerFiles;

/// <summary>Saves a new file as a draft. A document that already has a file is refused with that file's id.</summary>
public sealed class CreateCustomerFile(
    ICustomerFileRepository files, IUnitOfWork unitOfWork, DocumentHasher hasher, TimeProvider clock)
{
    public async Task<Result<CustomerFileDetails>> ExecuteAsync(
        Actor actor, CustomerFileInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        var now = clock.GetUtcNow();
        var validated = ValidatedInput.From(input, now);
        if (validated.Failure is not null)
        {
            return validated.Failure;
        }

        var valid = validated.Value;
        var document = hasher.Identify(valid.DocumentType, valid.IssuingCountry, valid.DocumentNumber!);
        if (await files.FindIdByFingerprintAsync(document.Fingerprint, cancellationToken) is { } existing)
        {
            return new DuplicateDocument(existing);
        }

        // The id carries the time, so ids sort by creation (paging depends on it).
        var file = CustomerFile.Create(Guid.CreateVersion7(now), valid.Person, document, valid.Risk, actor, now);
        files.Add(file);
        var fact = new AuditFact(
            now, actor, AuditAction.CustomerFileCreated, nameof(CustomerFile), file.Id, null, file.Status.ToString());
        return await files.CommitAsync(unitOfWork, file, fact, cancellationToken);
    }
}
