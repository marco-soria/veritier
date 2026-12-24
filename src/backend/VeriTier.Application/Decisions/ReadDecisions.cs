using VeriTier.Domain;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Application.Decisions;

/// <summary>The states of a file in the list of decisions. A draft is not there.</summary>
public enum DecisionState
{
    /// <summary>Submitted, and its case is finished or none is needed: somebody can decide now.</summary>
    Waiting,

    Approved,
    Rejected,
    InformationRequested,
}

/// <summary>How the case of a waiting file ended.</summary>
public enum CaseEnding
{
    NoCase,
    Dismissed,
    Escalated,
}

/// <summary>
/// As the caller sent it. Null does not filter, except that without a state the waiting files come. Without an order these start
/// with the oldest submission, and the others with the newest decision.
/// </summary>
public sealed class DecisionListInput
{
    public string? Text { get; init; }

    public string? State { get; init; }

    public string? Tier { get; init; }

    /// <summary>Only for the waiting files.</summary>
    public string? Ending { get; init; }

    public string? Order { get; init; }

    public string? After { get; init; }
}

public sealed class DecisionCriteria
{
    public required SearchText? Text { get; init; }

    public required DecisionState State { get; init; }

    public required DueDiligenceTier? Tier { get; init; }

    public required CaseEnding? Ending { get; init; }

    public required ListOrder Order { get; init; }

    /// <summary>
    /// The time that the order goes by, of the submission or of the decision, and the id of the file. Never the id of an assessment or a
    /// decision: with it, somebody could find the values behind the evidence of an erased file (ADR-0022).
    /// </summary>
    public required TimeCursor? After { get; init; }
}

/// <summary>The files that wait for a decision, or that have one.</summary>
public sealed class ListDecisionFiles(IDecisionQueries queries)
{
    public async Task<Result<ListPage<DecisionFileItem>>> ExecuteAsync(
        Actor actor, DecisionListInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        var reader = new CriteriaReader();
        var text = reader.Text(input.Text);
        var state = reader.Choice<DecisionState>("state", input.State) ?? DecisionState.Waiting;
        var criteria = new DecisionCriteria
        {
            Text = text,
            State = state,
            Tier = reader.Choice<DueDiligenceTier>("tier", input.Tier),
            Ending = reader.Choice<CaseEnding>("ending", input.Ending),
            Order = reader.Choice<ListOrder>("order", input.Order)
                ?? (state == DecisionState.Waiting ? ListOrder.OldestFirst : ListOrder.NewestFirst),
            After = input.After is null ? null : TimeCursor.Parse(input.After),
        };
        if (input.After is not null && criteria.After is null)
        {
            reader.Errors.Add(new FieldError("after", FieldCodes.Invalid));
        }

        if (criteria.Ending is not null && state != DecisionState.Waiting)
        {
            reader.Errors.Add(new FieldError("ending", FieldCodes.Invalid));
        }

        return reader.Errors.Count > 0
            ? new InvalidFields(reader.Errors)
            : await ListPage<DecisionFileItem>.ReadAsync(
                count => queries.ListAsync(criteria, actor.UserId, count, cancellationToken),
                () => queries.CountAsync(criteria, cancellationToken),
                criteria.After is null,
                file => new TimeCursor(file.Decision?.DecidedAt ?? file.SubmittedAt, file.Id).ToString());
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
