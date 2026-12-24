using Microsoft.EntityFrameworkCore;
using VeriTier.Application;
using VeriTier.Application.CustomerFiles;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Adapters.Persistence;

internal sealed class CustomerFileQueries(VeriTierDbContext database) : ICustomerFileQueries
{
    public Task<CustomerFileDetails?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        database.CustomerFiles.AsNoTracking().Where(file => file.Id == id).Select(file => new CustomerFileDetails
        {
            Id = file.Id,
            Status = file.Status.ToString(),
            Version = file.Version,
            GivenName = file.Person.GivenName.Value,
            FamilyName = file.Person.FamilyName.Value,
            DateOfBirth = (DateOnly?)file.Person.DateOfBirth,
            Nationality = file.Person.Nationality.Code,
            CountryOfResidence = file.Person.CountryOfResidence.Code,
            DocumentType = file.Document.Type.ToString(),
            DocumentIssuingCountry = file.Document.IssuingCountry.Code,
            DocumentLast4 = file.Document.Last4,
            Occupation = file.Risk.Occupation.ToString(),
            ExpectedMonthlyVolumeUsd = file.Risk.ExpectedMonthlyVolume.ToString(),
            SourceOfFunds = file.Risk.SourceOfFunds.ToString(),
            IsPoliticallyExposed = (bool?)file.Risk.IsPoliticallyExposed,
            Tier = file.Tier == null ? null : file.Tier.ToString(),
            Points = file.Points,
            NextReviewOn = file.NextReviewOn,
            CreatedAt = file.CreatedAt,
            UpdatedAt = file.UpdatedAt,
            Closing = database.FileClosures.Where(item => item.CustomerFileId == file.Id)
                .Select(item => new ClosingItem(item.Reason.ToString(), item.ClosedAt)).FirstOrDefault(),
            Erasure = database.FileErasures.Where(item => item.CustomerFileId == file.Id)
                .Select(item => new ErasureItem(item.Basis.ToString(), item.ErasedAt)).FirstOrDefault(),
        }).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CustomerFileListItem>> ListAsync(
        CustomerFileCriteria criteria, int count, CancellationToken cancellationToken)
    {
        var files = Matching(criteria);
        var newestFirst = criteria.Order == ListOrder.NewestFirst;
        if (criteria.After is { } after)
        {
            files = newestFirst ? files.Where(file => file.Id < after) : files.Where(file => file.Id > after);
        }

        // Ids sort by creation.
        files = newestFirst ? files.OrderByDescending(file => file.Id) : files.OrderBy(file => file.Id);
        return await files.Take(count).Select(file => new CustomerFileListItem
        {
            Id = file.Id,
            Status = file.Status.ToString(),
            GivenName = file.Person.GivenName.Value,
            FamilyName = file.Person.FamilyName.Value,
            Tier = file.Tier == null ? null : file.Tier.ToString(),
            Points = file.Points,
            CreatedAt = file.CreatedAt,
            UpdatedAt = file.UpdatedAt,
        }).ToListAsync(cancellationToken);
    }

    public Task<int> CountAsync(CustomerFileCriteria criteria, CancellationToken cancellationToken) =>
        Matching(criteria).CountAsync(cancellationToken);

    private IQueryable<CustomerFile> Matching(CustomerFileCriteria criteria)
    {
        var files = database.CustomerFiles.AsNoTracking();
        if (criteria.Status is { } status)
        {
            files = files.Where(file => file.Status == status);
        }

        if (criteria.Tier is { } tier)
        {
            files = files.Where(file => file.Tier == tier);
        }

        if (criteria.Text is { } text)
        {
            var found = database.IdsOfMatching(text);
            files = files.Where(file => found.Contains(file.Id));
        }

        return files;
    }
}
