using Microsoft.EntityFrameworkCore;
using VeriTier.Application.CustomerFiles;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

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
            DateOfBirth = file.Person.DateOfBirth,
            Nationality = file.Person.Nationality.Code,
            CountryOfResidence = file.Person.CountryOfResidence.Code,
            DocumentType = file.Document.Type.ToString(),
            DocumentIssuingCountry = file.Document.IssuingCountry.Code,
            DocumentLast4 = file.Document.Last4,
            Occupation = file.Risk.Occupation.ToString(),
            ExpectedMonthlyVolumeUsd = file.Risk.ExpectedMonthlyVolume.ToString(),
            SourceOfFunds = file.Risk.SourceOfFunds.ToString(),
            IsPoliticallyExposed = file.Risk.IsPoliticallyExposed,
            Tier = file.Tier == null ? null : file.Tier.ToString(),
            Points = file.Points,
            NextReviewOn = file.NextReviewOn,
            CreatedAt = file.CreatedAt,
            UpdatedAt = file.UpdatedAt,
        }).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CustomerFileListItem>> ListAsync(
        CustomerFileStatus? status, DueDiligenceTier? tier, Guid? after, int count, CancellationToken cancellationToken)
    {
        var files = database.CustomerFiles.AsNoTracking();
        if (status is not null)
        {
            files = files.Where(file => file.Status == status);
        }

        if (tier is not null)
        {
            files = files.Where(file => file.Tier == tier);
        }

        if (after is { } cursor)
        {
            files = files.Where(file => file.Id < cursor);
        }

        return await files.OrderByDescending(file => file.Id).Take(count).Select(file => new CustomerFileListItem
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
}
