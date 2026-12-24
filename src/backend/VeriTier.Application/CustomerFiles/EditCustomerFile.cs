using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Application.CustomerFiles;

/// <summary>Replaces every field of a draft or of a file that waits for information. The caller names the version they saw.</summary>
public sealed class EditCustomerFile(
    ICustomerFileRepository files, IUnitOfWork unitOfWork, DocumentHasher hasher, TimeProvider clock)
{
    public async Task<Result<CustomerFileDetails>> ExecuteAsync(
        Actor actor, Guid id, CustomerFileEdit input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        var now = clock.GetUtcNow();
        var validated = ValidatedInput.From(input, now);
        if (validated.Failure is not null)
        {
            return validated.Failure;
        }

        var file = await files.FindAsync(id, cancellationToken);
        if (file is null)
        {
            return new CustomerFileNotFound();
        }

        if (file.Version != input.Version)
        {
            return new StaleVersion();
        }

        if (!file.IsEditable)
        {
            return new NotADraft();
        }

        var valid = validated.Value;
        var document = valid.DocumentNumber is null
            ? file.KeepDocument(ValidatedInput.DocumentNumberField, valid.DocumentType, valid.IssuingCountry)
            : hasher.Identify(valid.DocumentType, valid.IssuingCountry, valid.DocumentNumber);
        if (document.Failure is not null)
        {
            return document.Failure;
        }

        if (await files.FindIdByFingerprintAsync(document.Value.Fingerprint, cancellationToken) is { } existing
            && existing != id)
        {
            return new DuplicateDocument(existing);
        }

        var before = file.Status.ToString();
        file.Edit(valid.Person, document.Value, valid.Risk, actor, now);
        var fact = new AuditFact(
            now, actor, AuditAction.CustomerFileEdited, nameof(CustomerFile), id, before, file.Status.ToString());
        return await files.CommitAsync(unitOfWork, file, fact, cancellationToken);
    }
}
