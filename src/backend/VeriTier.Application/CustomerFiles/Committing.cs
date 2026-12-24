using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Application.CustomerFiles;

internal static class Committing
{
    /// <summary>Commits, and gives a request that lost a race the same failure as the check before saving.</summary>
    public static async Task<Result<CustomerFileDetails>> CommitAsync(
        this ICustomerFileRepository files,
        IUnitOfWork unitOfWork,
        CustomerFile file,
        AuditFact fact,
        CancellationToken cancellationToken,
        params AuditFact[] more) =>
        await files.AnswerAsync(await unitOfWork.CommitAsync(fact, cancellationToken, more), file, cancellationToken);

    public static async Task<Result<CustomerFileDetails>> AnswerAsync(
        this ICustomerFileRepository files, CommitOutcome outcome, CustomerFile file, CancellationToken cancellationToken) =>
        outcome switch
        {
            CommitOutcome.Saved => CustomerFileDetails.From(file),
            CommitOutcome.StaleVersion => new StaleVersion(),
            // The transaction is over by now, so this reads what the other request committed.
            CommitOutcome.DuplicateDocument => new DuplicateDocument(
                await files.FindIdByFingerprintAsync(file.Document.Fingerprint, cancellationToken)
                ?? throw new InvalidOperationException("The file with the same document was not found.")),
            _ => throw new InvalidOperationException($"Unknown commit outcome {outcome}."),
        };
}
