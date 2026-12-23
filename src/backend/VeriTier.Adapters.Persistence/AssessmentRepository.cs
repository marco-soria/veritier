using Microsoft.EntityFrameworkCore;
using VeriTier.Application.RiskScoring;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.Persistence;

internal sealed class AssessmentRepository(VeriTierDbContext database) : IAssessmentRepository
{
    public void Add(ScreeningRun run, RiskAssessment assessment)
    {
        database.ScreeningRuns.Add(run);
        database.RiskAssessments.Add(assessment);
    }

    public Task<(ScreeningRun Run, RiskAssessment Assessment)?> FindAsync(Guid assessmentId, CancellationToken cancellationToken) =>
        LoadAsync(database.RiskAssessments.Where(assessment => assessment.Id == assessmentId), cancellationToken);

    // Ids sort by creation.
    public Task<(ScreeningRun Run, RiskAssessment Assessment)?> FindLatestAsync(
        Guid customerFileId, CancellationToken cancellationToken) =>
        LoadAsync(
            database.RiskAssessments.Where(assessment => assessment.CustomerFileId == customerFileId)
                .OrderByDescending(assessment => assessment.Id),
            cancellationToken);

    private async Task<(ScreeningRun Run, RiskAssessment Assessment)?> LoadAsync(
        IQueryable<RiskAssessment> wanted, CancellationToken cancellationToken)
    {
        // Neither ever changes, so they are not tracked.
        var assessment = await wanted.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return assessment is null
            ? null
            : (await database.ScreeningRuns.AsNoTracking().SingleAsync(run => run.Id == assessment.ScreeningRunId, cancellationToken),
                assessment);
    }
}
