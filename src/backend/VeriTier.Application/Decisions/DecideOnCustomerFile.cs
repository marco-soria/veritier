using VeriTier.Application.CustomerFiles;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;

namespace VeriTier.Application.Decisions;

/// <summary>What the caller sent. Closed-list values are text, so that a bad one gets its own field code.</summary>
public sealed class DecisionInput
{
    /// <summary>The version the caller saw.</summary>
    public int? Version { get; init; }

    public string? Kind { get; init; }

    public string? Reason { get; init; }

    public bool? Statement { get; init; }
}

/// <summary>Approves a file, rejects it or sends it back. Domain says whether the user can.</summary>
public sealed class DecideOnCustomerFile(
    IDecisionRepository decisions, ICustomerFileRepository files, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public async Task<Result<CustomerFileDetails>> ExecuteAsync(
        Actor actor, Guid id, DecisionInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<FieldError>();
        if (input.Version is null)
        {
            errors.Add(new FieldError(ValidatedInput.VersionField, FieldCodes.Required));
        }

        var kind = Take<DecisionKind>("kind", input.Kind);
        var reason = input.Reason is null ? null : Take<DecisionReason>(CustomerFileDecision.ReasonField, input.Reason);
        if (errors.Count > 0)
        {
            return new InvalidFields(errors);
        }

        var basis = await decisions.FindBasisAsync(id, cancellationToken);
        if (basis is null)
        {
            return new CustomerFileNotFound();
        }

        var now = clock.GetUtcNow();
        var before = basis.File.Status.ToString();
        var decided = CustomerFileDecision.Decide(
            Guid.CreateVersion7(now), basis, input.Version!.Value, kind!.Value, reason, input.Statement ?? false, actor, now);
        if (decided.Failure is not null)
        {
            return decided.Failure;
        }

        decisions.Add(decided.Value);
        var fact = new AuditFact(
            now, actor, ActionOf(kind.Value), nameof(CustomerFile), id, before, basis.File.Status.ToString(),
            EvidenceHash: DecisionEvidence.ComputeHash(decided.Value));
        return await files.CommitAsync(unitOfWork, basis.File, fact, cancellationToken);

        T? Take<T>(string field, string? text)
            where T : struct, Enum
        {
            var parsed = ClosedList.Parse<T>(field, text);
            if (parsed.Failure is null)
            {
                return parsed.Value;
            }

            errors.AddRange(((InvalidFields)parsed.Failure).Errors);
            return null;
        }
    }

    private static AuditAction ActionOf(DecisionKind kind) => kind switch
    {
        DecisionKind.Approve => AuditAction.CustomerFileApproved,
        DecisionKind.Reject => AuditAction.CustomerFileRejected,
        DecisionKind.RequestInformation => AuditAction.InformationRequested,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
