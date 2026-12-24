using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Application.CustomerFiles;

/// <summary>As the caller sent it. Null does not filter, and without an order the newest file comes first.</summary>
public sealed class CustomerFileListInput
{
    public string? Text { get; init; }

    public string? Status { get; init; }

    public string? Tier { get; init; }

    public string? Order { get; init; }

    public Guid? After { get; init; }
}

public sealed class CustomerFileCriteria
{
    public required SearchText? Text { get; init; }

    public required CustomerFileStatus? Status { get; init; }

    public required DueDiligenceTier? Tier { get; init; }

    public required ListOrder Order { get; init; }

    /// <summary>The last file of the page before. A position in the order, so any id gives an answer.</summary>
    public required Guid? After { get; init; }
}

public sealed class ListCustomerFiles(ICustomerFileQueries queries)
{
    public async Task<Result<ListPage<CustomerFileListItem>>> ExecuteAsync(
        CustomerFileListInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var reader = new CriteriaReader();
        var criteria = new CustomerFileCriteria
        {
            Text = reader.Text(input.Text),
            Status = reader.Choice<CustomerFileStatus>("status", input.Status),
            Tier = reader.Choice<DueDiligenceTier>("tier", input.Tier),
            Order = reader.Choice<ListOrder>("order", input.Order) ?? ListOrder.NewestFirst,
            After = input.After,
        };
        return reader.Errors.Count > 0
            ? new InvalidFields(reader.Errors)
            : await ListPage<CustomerFileListItem>.ReadAsync(
                count => queries.ListAsync(criteria, count, cancellationToken),
                () => queries.CountAsync(criteria, cancellationToken),
                input.After is null,
                file => file.Id.ToString("D"));
    }
}
