using VeriTier.Domain.Decisions;

namespace VeriTier.Application.Decisions;

/// <summary>Loads what a decision depends on and adds decisions. They are saved by <see cref="IUnitOfWork"/> and never change.</summary>
public interface IDecisionRepository
{
    /// <summary>Null when there is no such file. Changes of the file are saved.</summary>
    Task<DecisionBasis?> FindBasisAsync(Guid customerFileId, CancellationToken cancellationToken);

    /// <summary>The same, only for reading. For <see cref="GetDecisionOptions"/> alone (ADR-0017).</summary>
    Task<DecisionBasis?> ReadBasisAsync(Guid customerFileId, CancellationToken cancellationToken);

    void Add(CustomerFileDecision decision);
}

public interface IDecisionQueries
{
    /// <summary>The waiting files in the order of their submission, and the others in the order of their newest decision.</summary>
    /// <param name="userId">Who is asking, to say what they did. The answer has no user id.</param>
    Task<IReadOnlyList<DecisionFileItem>> ListAsync(
        DecisionCriteria criteria, Guid userId, int count, CancellationToken cancellationToken);

    /// <summary>All that match, wherever the page starts.</summary>
    Task<int> CountAsync(DecisionCriteria criteria, CancellationToken cancellationToken);

    /// <summary>Newest first, or null when there is no such file.</summary>
    /// <param name="userId">Who is asking, to say what they did. The answer has no user id.</param>
    Task<IReadOnlyList<DecisionItem>?> ListOfFileAsync(Guid customerFileId, Guid userId, CancellationToken cancellationToken);
}
