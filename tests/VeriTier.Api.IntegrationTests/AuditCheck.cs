using Microsoft.Extensions.DependencyInjection;
using VeriTier.Application.Audit;

namespace VeriTier.Api.IntegrationTests;

/// <summary>The check of ADR-0018 over a database, as an Admin runs it.</summary>
internal static class AuditCheck
{
    /// <returns>Each failure as its code and the id of what it is about. Empty when the database is intact.</returns>
    public static async Task<List<string>> RunAsync(IServiceProvider services) =>
        [.. (await ReportAsync(services)).Failures.Select(failure => $"{failure.Code} {failure.SubjectId}")];

    public static async Task<AuditCheckReport> ReportAsync(IServiceProvider services, KeptHeadInput? kept = null)
    {
        await using var scope = services.CreateAsyncScope();
        var report = (await scope.ServiceProvider.GetRequiredService<CheckAuditTrail>()
            .ExecuteAsync(kept, TestContext.Current.CancellationToken)).Value;
        // What could not be checked always has a failure that says why.
        Assert.True(report.FailureCount > 0 || report.Groups.All(group => group.NotChecked == 0));
        Assert.Equal(report.FailureCount, report.Groups.Sum(group => group.Failures));
        return report;
    }
}
