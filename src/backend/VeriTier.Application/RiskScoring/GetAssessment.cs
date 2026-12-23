using VeriTier.Domain;

namespace VeriTier.Application.RiskScoring;

/// <summary>Why a file has its tier, as it was stored. A draft has no assessment.</summary>
public sealed class GetAssessment(IAssessmentQueries queries)
{
    public async Task<Result<AssessmentDetails>> ExecuteAsync(Guid customerFileId, CancellationToken cancellationToken)
    {
        var assessment = await queries.GetLatestAsync(customerFileId, cancellationToken);
        return assessment is null ? new AssessmentNotFound() : assessment;
    }
}
