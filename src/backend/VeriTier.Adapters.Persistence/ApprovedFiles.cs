using Microsoft.EntityFrameworkCore;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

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

    /// <summary>
    /// The comparisons that ask for a review, at most one for each file: the newest one of the newest assessment of an approved file,
    /// when it has new hits. So a later comparison without new hits ends the alert, and so does the review.
    /// </summary>
    public static IQueryable<FileComparison> Alerts(this VeriTierDbContext database) =>
        database.FileComparisons.AsNoTracking().Where(comparison =>
            comparison.NewHits > 0
            && database.CustomerFiles.Any(file => file.Id == comparison.CustomerFileId && file.Status == CustomerFileStatus.Approved)
            && !database.FileComparisons.Any(later =>
                later.RiskAssessmentId == comparison.RiskAssessmentId && later.ListNumber > comparison.ListNumber)
            && !database.RiskAssessments.Any(later =>
                later.CustomerFileId == comparison.CustomerFileId && later.Id > comparison.RiskAssessmentId));
}
