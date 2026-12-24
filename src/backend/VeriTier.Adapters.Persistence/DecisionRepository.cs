using Microsoft.EntityFrameworkCore;
using VeriTier.Application.Decisions;
using VeriTier.Application.RiskScoring;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;

namespace VeriTier.Adapters.Persistence;

internal sealed class DecisionRepository(VeriTierDbContext database, IAssessmentRepository assessments) : IDecisionRepository
{
    public Task<DecisionBasis?> FindBasisAsync(Guid customerFileId, CancellationToken cancellationToken) =>
        LoadAsync(database.CustomerFiles, customerFileId, cancellationToken);

    public Task<DecisionBasis?> ReadBasisAsync(Guid customerFileId, CancellationToken cancellationToken) =>
        LoadAsync(database.CustomerFiles.AsNoTracking(), customerFileId, cancellationToken);

    public void Add(CustomerFileDecision decision) => database.CustomerFileDecisions.Add(decision);

    /// <remarks>The file comes first: what is newer than it makes its version stale, and the commit notices.</remarks>
    private async Task<DecisionBasis?> LoadAsync(
        IQueryable<CustomerFile> files, Guid id, CancellationToken cancellationToken)
    {
        var file = await files.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (file is null)
        {
            return null;
        }

        var cases = await database.ReviewCases.AsNoTracking().Where(item => item.CustomerFileId == id).ToListAsync(cancellationToken);
        if (await assessments.FindLatestAsync(id, cancellationToken) is not var (run, assessment))
        {
            return new DecisionBasis(file, null, cases);
        }

        var list = await database.ScreeningLists.AsNoTracking()
            .SingleAsync(item => item.Id == run.ScreeningListId, cancellationToken);
        return new DecisionBasis(file, (run, assessment, list), cases);
    }
}
