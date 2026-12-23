namespace VeriTier.Application.CustomerFiles;

public sealed class ListCustomerFiles(ICustomerFileQueries queries)
{
    public const int PageSize = 50;

    public async Task<CustomerFilePage> ExecuteAsync(Guid? after, CancellationToken cancellationToken)
    {
        // One more than a page tells whether there is another.
        var files = await queries.ListAsync(after, PageSize + 1, cancellationToken);
        return files.Count > PageSize
            ? new CustomerFilePage([.. files.Take(PageSize)], files[PageSize - 1].Id)
            : new CustomerFilePage(files, null);
    }
}
