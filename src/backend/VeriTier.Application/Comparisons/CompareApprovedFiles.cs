using VeriTier.Application.RiskScoring;
using VeriTier.Application.Screening;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.Application.Comparisons;

public sealed class GetComparisonStatus(IComparisonQueries queries)
{
    public Task<ComparisonStatus> ExecuteAsync(CancellationToken cancellationToken) => queries.GetStatusAsync(cancellationToken);
}

public sealed class CompareInput
{
    /// <summary>The list version that the caller saw.</summary>
    public int? ListNumber { get; init; }
}

/// <param name="Compared">Saved by this request. Somebody else can compare the same files at the same moment.</param>
/// <param name="Left">Read from the database at the end.</param>
public sealed record ComparisonProgress(int ListNumber, int Compared, int WithNewHits, int Left);

/// <summary>
/// Compares the next approved files with the active list (ADR-0021). Each file has its own commit, so a run that stopped half way
/// is completed by the next request. It changes no file, and whoever runs it does not become a preparer.
/// </summary>
public sealed class CompareApprovedFiles(
    IComparisonRepository comparisons,
    IAssessmentRepository assessments,
    IScreeningListRepository lists,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Measured in ADR-0021: a request stays far below one second, and a long run below the rate limit.</summary>
    public const int FilesPerRequest = 50;

    public const string ListNumberField = "listNumber";

    public async Task<Result<ComparisonProgress>> ExecuteAsync(Actor actor, CompareInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        if (input.ListNumber is null)
        {
            return new InvalidFields(ListNumberField, FieldCodes.Required);
        }

        if (!actor.Roles.Overlaps([Role.Analyst, Role.Reviewer]))
        {
            return new ReadOnlyUser();
        }

        if (await lists.FindActiveAsync(cancellationToken) is not { } active)
        {
            return new NoScreeningList();
        }

        if (active.Number != input.ListNumber)
        {
            return new ListChanged();
        }

        var approvedLists = new Dictionary<Guid, ScreeningListVersion>();
        var (compared, withNewHits) = (0, 0);
        foreach (var id in await comparisons.ListWaitingAsync(active.Number, FilesPerRequest, cancellationToken))
        {
            if (await CompareAsync(actor, id, active, approvedLists, cancellationToken) is { } newHits)
            {
                compared++;
                withNewHits += newHits > 0 ? 1 : 0;
            }
        }

        return new ComparisonProgress(
            active.Number, compared, withNewHits, await comparisons.CountWaitingAsync(active.Number, cancellationToken));
    }

    /// <returns>The number of new hits. Null when the file changed meanwhile or somebody else compared it: that is no error.</returns>
    private async Task<int?> CompareAsync(
        Actor actor, Guid id, ScreeningListVersion active, Dictionary<Guid, ScreeningListVersion> approvedLists,
        CancellationToken cancellationToken)
    {
        // The file comes first: with a newer assessment the condition below fails.
        if (await comparisons.FindApprovedAsync(id, cancellationToken) is not { } file
            || await assessments.FindLatestAsync(id, cancellationToken) is not var (run, assessment)
            || run.ListNumber >= active.Number)
        {
            return null;
        }

        if (!approvedLists.TryGetValue(run.ScreeningListId, out var approvedList))
        {
            approvedList = await lists.FindAsync(run.ScreeningListId, cancellationToken)
                ?? throw new InvalidOperationException("The list version of an assessment was not found.");
            approvedLists.Add(approvedList.Id, approvedList);
        }

        // Everything is computed before the commit, which holds the lock of the audit chain.
        var now = clock.GetUtcNow();
        var comparison = FileComparison.Compare(Guid.CreateVersion7(now), file, (run, assessment, approvedList), active, actor, now);
        comparisons.Add(comparison);
        var state = file.Status.ToString();
        var fact = new AuditFact(
            now, actor, AuditAction.ApprovedFileScreened, nameof(CustomerFile), id, state, state, active.Number,
            EvidenceHash: ComparisonEvidence.ComputeHash(comparison));
        // A comparison does not change the version of the file, so only this notices a review that started meanwhile.
        return await unitOfWork.CommitIfAsync(
            token => comparisons.IsWaitingAsync(id, assessment.Id, active.Number, token), fact, cancellationToken) switch
        {
            CommitOutcome.Saved => comparison.NewHits,
            CommitOutcome.ConditionNotMet => null,
            var outcome => throw new InvalidOperationException($"Unknown commit outcome {outcome}."),
        };
    }
}
