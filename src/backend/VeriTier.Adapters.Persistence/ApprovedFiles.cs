using Microsoft.EntityFrameworkCore;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Adapters.Persistence;

/// <summary>An approved file with the assessment that the approval was based on, which is its newest.</summary>
internal sealed class ApprovedFile
{
    public required CustomerFile File { get; init; }

    public required RiskAssessment Assessment { get; init; }
}

/// <summary>The conditions about comparisons, once for the command and the queries.</summary>
internal static class ApprovedFiles
{
    public static IQueryable<ApprovedFile> Approved(this VeriTierDbContext database) =>
        from file in database.CustomerFiles.AsNoTracking()
        where file.Status == CustomerFileStatus.Approved
        join assessment in database.RiskAssessments.AsNoTracking() on file.Id equals assessment.CustomerFileId
        // Ids sort by creation.
        where !database.RiskAssessments.Any(other => other.CustomerFileId == file.Id && other.Id > assessment.Id)
        select new ApprovedFile { File = file, Assessment = assessment };

    /// <summary>Neither approved with this list version nor compared with it.</summary>
    public static IQueryable<ApprovedFile> WaitingFor(this VeriTierDbContext database, int listNumber) =>
        database.Approved().Where(item =>
            !database.ScreeningRuns.Any(run => run.Id == item.Assessment.ScreeningRunId && run.ListNumber >= listNumber)
            && !database.FileComparisons.Any(comparison =>
                comparison.RiskAssessmentId == item.Assessment.Id && comparison.ListNumber >= listNumber));

    /// <summary>The newest comparison decides, so a later one without new hits ends the alert.</summary>
    public static IQueryable<ApprovedFile> WithNewHits(this VeriTierDbContext database) =>
        database.Approved().Where(item => database.FileComparisons.Any(comparison =>
            comparison.RiskAssessmentId == item.Assessment.Id && comparison.NewHits > 0
            && !database.FileComparisons.Any(later =>
                later.RiskAssessmentId == item.Assessment.Id && later.ListNumber > comparison.ListNumber)));
}
