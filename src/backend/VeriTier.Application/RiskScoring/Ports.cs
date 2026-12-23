using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Application.RiskScoring;

/// <summary>Adds a run with its assessment. They are saved by <see cref="IUnitOfWork"/> and never change.</summary>
public interface IAssessmentRepository
{
    void Add(ScreeningRun run, RiskAssessment assessment);
}

public interface IAssessmentQueries
{
    /// <summary>The newest assessment of the file, or null when it has none.</summary>
    Task<AssessmentDetails?> GetLatestAsync(Guid customerFileId, CancellationToken cancellationToken);
}
