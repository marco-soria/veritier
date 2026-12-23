using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Adapters.Persistence;

public sealed class VeriTierDbContext(DbContextOptions<VeriTierDbContext> options) : DbContext(options)
{
    internal const string FingerprintIndex = "ix_customer_files_document_fingerprint";
    internal const string PreparersKey = "pk_customer_file_preparers";

    public DbSet<CustomerFile> CustomerFiles => Set<CustomerFile>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Country>()
            .HaveConversion<CountryConverter>().HaveMaxLength(2).AreFixedLength();
        configurationBuilder.Properties<PersonName>().HaveConversion<PersonNameConverter>().HaveMaxLength(PersonName.MaxLength);
        // Every closed list is stored by name.
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CustomerFile>(file =>
        {
            file.ToTable("customer_files");
            file.Property(item => item.Id).ValueGeneratedNever();
            file.Property(item => item.Version).IsConcurrencyToken();
            file.OwnsOne(item => item.Person, person =>
            {
                person.Property(item => item.GivenName).HasColumnName("given_name");
                person.Property(item => item.FamilyName).HasColumnName("family_name");
                person.Property(item => item.DateOfBirth).HasColumnName("date_of_birth");
                person.Property(item => item.Nationality).HasColumnName("nationality");
                person.Property(item => item.CountryOfResidence).HasColumnName("country_of_residence");
            });
            file.OwnsOne(item => item.Document, document =>
            {
                document.Property(item => item.Type).HasColumnName("document_type");
                document.Property(item => item.IssuingCountry).HasColumnName("document_issuing_country");
                document.Property(item => item.Fingerprint).HasColumnName("document_fingerprint");
                document.Property(item => item.Last4).HasColumnName("document_last4").HasMaxLength(4).IsFixedLength();
                document.HasIndex(item => item.Fingerprint).IsUnique().HasDatabaseName(FingerprintIndex);
            });
            file.OwnsOne(item => item.Risk, risk =>
            {
                risk.Property(item => item.Occupation).HasColumnName("occupation");
                risk.Property(item => item.ExpectedMonthlyVolume).HasColumnName("expected_monthly_volume_usd");
                risk.Property(item => item.SourceOfFunds).HasColumnName("source_of_funds");
                risk.Property(item => item.IsPoliticallyExposed).HasColumnName("is_politically_exposed");
            });
            file.Navigation(item => item.Person).IsRequired();
            file.Navigation(item => item.Document).IsRequired();
            file.Navigation(item => item.Risk).IsRequired();
            file.OwnsMany(item => item.Preparers, preparer =>
            {
                preparer.ToTable("customer_file_preparers");
                preparer.WithOwner().HasForeignKey("CustomerFileId");
                preparer.HasKey("CustomerFileId", nameof(Preparer.UserId)).HasName(PreparersKey);
                preparer.Property(item => item.UserId).ValueGeneratedNever();
            });
        });

        modelBuilder.Entity<AuditEntry>(entry =>
        {
            entry.ToTable("audit_entries");
            entry.HasKey(item => item.Sequence);
            entry.Property(item => item.Sequence).ValueGeneratedNever();
            // One successor per entry, so the chain cannot fork.
            entry.HasIndex(item => item.PreviousHash).IsUnique();
        });
    }

    private sealed class CountryConverter() : ValueConverter<Country, string>(
        country => country.Code, code => Country.FromStored(code));

    private sealed class PersonNameConverter() : ValueConverter<PersonName, string>(
        name => name.Value, value => PersonName.FromStored(value));
}
