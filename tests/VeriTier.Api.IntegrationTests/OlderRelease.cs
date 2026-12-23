using Microsoft.Extensions.DependencyInjection;
using VeriTier.Application;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.RiskScoring;
using VeriTier.Application.Screening;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Api.IntegrationTests;

/// <summary>What the release before the cases did. docs/runbooks/release.md has the same with the real one.</summary>
internal static class OlderRelease
{
    /// <summary>Submits a draft and opens no case.</summary>
    public static async Task SubmitAsync(IServiceProvider services, Guid fileId, Actor actor)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var file = (await provider.GetRequiredService<ICustomerFileRepository>().FindAsync(fileId, cancellationToken))!;
        var list = (await provider.GetRequiredService<IScreeningListRepository>().FindActiveAsync(cancellationToken))!;
        var now = DateTimeOffset.UtcNow;
        var run = ScreeningRun.Screen(Guid.CreateVersion7(now), file, list, now);
        var assessment = RiskAssessment.Assess(Guid.CreateVersion7(now), file, run, now);
        file.Submit(assessment, actor, now);
        provider.GetRequiredService<IAssessmentRepository>().Add(run, assessment);
        Assert.Equal(CommitOutcome.Saved, await provider.GetRequiredService<IUnitOfWork>().CommitAsync(
            new AuditFact(
                now, actor, AuditAction.CustomerFileSubmitted, nameof(CustomerFile), fileId, "Draft", "Submitted",
                run.ListNumber, assessment.PolicyVersion, AssessmentEvidence.ComputeHash(run, assessment)),
            cancellationToken));
    }
}
