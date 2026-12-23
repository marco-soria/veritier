using VeriTier.Domain;

namespace VeriTier.Application.CustomerFiles;

/// <summary>
/// The id of the file that has the document of this input, or null. The input is validated as on saving. Only the demo data
/// uses it (ADR-0015): there is no endpoint, because the answer tells whether a document is known.
/// </summary>
public sealed class FindCustomerFileByDocument(ICustomerFileRepository files, DocumentHasher hasher, TimeProvider clock)
{
    public async Task<Result<Guid?>> ExecuteAsync(CustomerFileInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var validated = ValidatedInput.From(input, clock.GetUtcNow());
        if (validated.Failure is not null)
        {
            return validated.Failure;
        }

        var valid = validated.Value;
        var document = hasher.Identify(valid.DocumentType, valid.IssuingCountry, valid.DocumentNumber!);
        return await files.FindIdByFingerprintAsync(document.Fingerprint, cancellationToken);
    }
}
