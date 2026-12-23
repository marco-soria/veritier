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
}
