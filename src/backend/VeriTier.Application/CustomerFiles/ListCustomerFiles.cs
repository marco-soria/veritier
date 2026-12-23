using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Application.CustomerFiles;

public sealed class ListCustomerFiles(ICustomerFileQueries queries)
{
    public const int PageSize = 50;

    /// <summary>The filters are exact names of their closed lists. Null does not filter.</summary>
    public async Task<Result<CustomerFilePage>> ExecuteAsync(
        string? status, string? tier, Guid? after, CancellationToken cancellationToken)
    {
        var errors = new List<FieldError>();
        var wantedStatus = Take<CustomerFileStatus>("status", status);
        var wantedTier = Take<DueDiligenceTier>("tier", tier);
        if (errors.Count > 0)
        {
            return new InvalidFields(errors);
        }

        // One more than a page tells whether there is another.
        var files = await queries.ListAsync(wantedStatus, wantedTier, after, PageSize + 1, cancellationToken);
        return files.Count > PageSize
            ? new CustomerFilePage([.. files.Take(PageSize)], files[PageSize - 1].Id)
            : new CustomerFilePage(files, null);

        T? Take<T>(string field, string? text)
            where T : struct, Enum
        {
            if (text is null)
            {
                return null;
            }

            var parsed = ClosedList.Parse<T>(field, text);
            if (parsed.Failure is null)
            {
                return parsed.Value;
            }

            errors.AddRange(((InvalidFields)parsed.Failure).Errors);
            return null;
        }
    }
}
