using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Application.Decisions;

/// <summary>The queue of files that can get a decision now, by somebody.</summary>
public sealed class ListWaitingFiles(IDecisionQueries queries)
{
    public const int PageSize = 50;

    /// <summary>The filter is an exact name of its closed list. Null does not filter.</summary>
    public async Task<Result<WaitingFilePage>> ExecuteAsync(string? tier, Guid? after, CancellationToken cancellationToken)
    {
        DueDiligenceTier? wanted = null;
        if (tier is not null)
        {
            var parsed = ClosedList.Parse<DueDiligenceTier>("tier", tier);
            if (parsed.Failure is not null)
            {
                return parsed.Failure;
            }

            wanted = parsed.Value;
        }

        // One more than a page tells whether there is another.
        var files = await queries.ListWaitingAsync(wanted, after, PageSize + 1, cancellationToken);
        return files.Count > PageSize
            ? new WaitingFilePage([.. files.Take(PageSize)], files[PageSize - 1].AssessmentId)
            : new WaitingFilePage(files, null);
    }
}

/// <summary>
/// What the user can decide now, and why not the rest. The only query that loads aggregates, so that the rule and its facts
/// exist once (ADR-0017).
/// </summary>
public sealed class GetDecisionOptions(IDecisionRepository decisions, TimeProvider clock)
{
    public async Task<Result<DecisionOptions>> ExecuteAsync(
        Actor actor, Guid customerFileId, CancellationToken cancellationToken)
    {
        var basis = await decisions.ReadBasisAsync(customerFileId, cancellationToken);
        return basis is null
            ? new CustomerFileNotFound()
            : new DecisionOptions(DecisionRule.Evaluate(basis, basis.File.Version, actor, clock.GetUtcNow()));
    }
}

/// <param name="items">One for each kind of decision.</param>
public sealed class DecisionOptions(IReadOnlyList<DecisionOption> items)
{
    public IReadOnlyList<DecisionOption> Items { get; } = items;
}

/// <summary>Every decision on a file, newest first.</summary>
public sealed class ListDecisions(IDecisionQueries queries)
{
    public async Task<Result<DecisionList>> ExecuteAsync(Actor actor, Guid customerFileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var items = await queries.ListOfFileAsync(customerFileId, actor.UserId, cancellationToken);
        return items is null ? new CustomerFileNotFound() : new DecisionList(items);
    }
}

/// <param name="items">Newest first.</param>
public sealed class DecisionList(IReadOnlyList<DecisionItem> items)
{
    public IReadOnlyList<DecisionItem> Items { get; } = items;
}
