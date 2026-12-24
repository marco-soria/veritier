using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Retention;
using VeriTier.Domain.Reviews;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.Persistence;

public sealed class VeriTierDbContext(DbContextOptions<VeriTierDbContext> options) : DbContext(options)
{
    internal const string FingerprintIndex = "ix_customer_files_document_fingerprint";
    internal const string PreparersKey = "pk_customer_file_preparers";

    internal const string ListNumberIndex = "ix_screening_lists_number";
    internal const string ListEditionIndex = "ix_screening_lists_edition";

    internal const string CaseAssessmentIndex = "ix_review_cases_risk_assessment_id";
    internal const string FindingsKey = "pk_review_case_findings";

    internal const string DecisionAssessmentIndex = "ix_customer_file_decisions_risk_assessment_id";

    internal const string ReviewAssessmentIndex = "ix_file_reviews_risk_assessment_id";

    internal const string ClosureFileIndex = "ix_file_closures_customer_file_id";

    /// <summary>The personal and declared values of a file.</summary>
    private const string DataColumns =
        "given_name, family_name, date_of_birth, nationality, country_of_residence, document_type, document_issuing_country, "
        + "document_fingerprint, document_last4, occupation, expected_monthly_volume_usd, source_of_funds, is_politically_exposed";

    public DbSet<CustomerFile> CustomerFiles => Set<CustomerFile>();

    public DbSet<ScreeningListVersion> ScreeningLists => Set<ScreeningListVersion>();

    public DbSet<ScreeningRun> ScreeningRuns => Set<ScreeningRun>();

    public DbSet<RiskAssessment> RiskAssessments => Set<RiskAssessment>();

    public DbSet<ReviewCase> ReviewCases => Set<ReviewCase>();

    public DbSet<CustomerFileDecision> CustomerFileDecisions => Set<CustomerFileDecision>();

    public DbSet<FileReview> FileReviews => Set<FileReview>();

    public DbSet<FileComparison> FileComparisons => Set<FileComparison>();

    public DbSet<FileClosure> FileClosures => Set<FileClosure>();

    public DbSet<FileErasure> FileErasures => Set<FileErasure>();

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
            // EF Core loads a part with one missing value as null, without an error. This keeps every file whole or erased.
            file.ToTable("customer_files", table => table.HasCheckConstraint(
                "ck_customer_files_whole_or_erased",
                $"CASE WHEN status = 'Erased' THEN num_nonnulls({DataColumns}, tier, points, next_review_on) = 0 "
                + $"ELSE num_nulls({DataColumns}) = 0 END"));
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
            // Null in an erased file. The getters throw then; EF Core uses the fields.
            file.Navigation(item => item.Person).IsRequired(false);
            file.Navigation(item => item.Document).IsRequired(false);
            file.Navigation(item => item.Risk).IsRequired(false);
            file.OwnsMany(item => item.Preparers, preparer =>
            {
                preparer.ToTable("customer_file_preparers");
                preparer.WithOwner().HasForeignKey("CustomerFileId");
                preparer.HasKey("CustomerFileId", nameof(Preparer.UserId)).HasName(PreparersKey);
                preparer.Property(item => item.UserId).ValueGeneratedNever();
            });
        });

        modelBuilder.Entity<ScreeningListVersion>(list =>
        {
            list.ToTable("screening_lists");
            list.Property(item => item.Id).ValueGeneratedNever();
            list.Property(item => item.Edition).HasMaxLength(ScreeningListVersion.MaxEditionLength);
            list.Property(item => item.Threshold).HasPrecision(5, 4);
            list.HasIndex(item => item.Number).IsUnique().HasDatabaseName(ListNumberIndex);
            list.HasIndex(item => item.Edition).IsUnique().HasDatabaseName(ListEditionIndex);
            list.OwnsMany(item => item.Entries, entry =>
            {
                entry.ToTable("screening_entries");
                entry.WithOwner().HasForeignKey("ScreeningListId");
                entry.HasKey("ScreeningListId", nameof(ScreeningEntry.Reference));
                // Bytewise, so that paging does not depend on the server's language.
                entry.Property(item => item.Reference).HasMaxLength(ScreeningEntry.MaxReferenceLength).UseCollation("C");
                // The conventions above do not reach the elements of a list.
                entry.PrimitiveCollection(item => item.OtherNames)
                    .ElementType(name => name.HasConversion<PersonNameConverter>());
                entry.PrimitiveCollection(item => item.Nationalities)
                    .ElementType(country => country.HasConversion<CountryConverter>());
            });
        });

        modelBuilder.Entity<ScreeningRun>(run =>
        {
            run.ToTable("screening_runs");
            run.Property(item => item.Id).ValueGeneratedNever();
            run.Property(item => item.Threshold).HasPrecision(5, 4);
            run.HasOne<CustomerFile>().WithMany().HasForeignKey(item => item.CustomerFileId).OnDelete(DeleteBehavior.Restrict);
            run.HasOne<ScreeningListVersion>().WithMany().HasForeignKey(item => item.ScreeningListId)
                .OnDelete(DeleteBehavior.Restrict);
            run.OwnsMany(item => item.Hits, hit =>
            {
                hit.ToTable("screening_run_hits");
                hit.WithOwner().HasForeignKey("ScreeningRunId");
                hit.HasKey("ScreeningRunId", nameof(ScreeningRunHit.Reference));
                hit.Property(item => item.Reference).HasMaxLength(ScreeningEntry.MaxReferenceLength).UseCollation("C");
                hit.Property(item => item.SortedText).HasPrecision(5, 4);
                hit.Property(item => item.TokenAlignment).HasPrecision(5, 4);
            });
        });

        modelBuilder.Entity<RiskAssessment>(assessment =>
        {
            assessment.ToTable("risk_assessments");
            assessment.Property(item => item.Id).ValueGeneratedNever();
            assessment.HasOne<CustomerFile>().WithMany().HasForeignKey(item => item.CustomerFileId)
                .OnDelete(DeleteBehavior.Restrict);
            assessment.HasOne<ScreeningRun>().WithMany().HasForeignKey(item => item.ScreeningRunId)
                .OnDelete(DeleteBehavior.Restrict);
            assessment.PrimitiveCollection(item => item.Rules).ElementType(rule => rule.HasConversion<string>());
            assessment.OwnsMany(item => item.Contributions, contribution =>
            {
                contribution.ToTable("risk_contributions");
                contribution.WithOwner().HasForeignKey("RiskAssessmentId");
                contribution.HasKey("RiskAssessmentId", nameof(RiskContribution.Position));
                contribution.Property(item => item.Position).ValueGeneratedNever();
                contribution.PrimitiveCollection(item => item.Causes).ElementType(cause => cause.HasConversion<string>());
            });
        });

        modelBuilder.Entity<ReviewCase>(reviewCase =>
        {
            reviewCase.ToTable("review_cases");
            reviewCase.Property(item => item.Id).ValueGeneratedNever();
            reviewCase.Property(item => item.Version).IsConcurrencyToken();
            reviewCase.HasOne<CustomerFile>().WithMany().HasForeignKey(item => item.CustomerFileId)
                .OnDelete(DeleteBehavior.Restrict);
            reviewCase.HasOne<RiskAssessment>().WithMany().HasForeignKey(item => item.RiskAssessmentId)
                .OnDelete(DeleteBehavior.Restrict);
            reviewCase.HasIndex(item => item.RiskAssessmentId).IsUnique().HasDatabaseName(CaseAssessmentIndex);
            reviewCase.OwnsMany(item => item.Findings, finding =>
            {
                finding.ToTable("review_case_findings");
                finding.WithOwner().HasForeignKey("ReviewCaseId");
                finding.HasKey("ReviewCaseId", nameof(ReviewCaseFinding.Reference)).HasName(FindingsKey);
                finding.Property(item => item.Reference).HasMaxLength(ScreeningEntry.MaxReferenceLength).UseCollation("C");
            });
        });

        modelBuilder.Entity<CustomerFileDecision>(decision =>
        {
            decision.ToTable("customer_file_decisions");
            decision.Property(item => item.Id).ValueGeneratedNever();
            decision.HasOne<CustomerFile>().WithMany().HasForeignKey(item => item.CustomerFileId)
                .OnDelete(DeleteBehavior.Restrict);
            decision.HasOne<RiskAssessment>().WithMany().HasForeignKey(item => item.RiskAssessmentId)
                .OnDelete(DeleteBehavior.Restrict);
            // One decision for each submission.
            decision.HasIndex(item => item.RiskAssessmentId).IsUnique().HasDatabaseName(DecisionAssessmentIndex);
        });

        modelBuilder.Entity<FileReview>(review =>
        {
            review.ToTable("file_reviews");
            review.Property(item => item.Id).ValueGeneratedNever();
            review.HasOne<CustomerFile>().WithMany().HasForeignKey(item => item.CustomerFileId)
                .OnDelete(DeleteBehavior.Restrict);
            review.HasOne<RiskAssessment>().WithMany().HasForeignKey(item => item.RiskAssessmentId)
                .OnDelete(DeleteBehavior.Restrict);
            // One review for each approval.
            review.HasIndex(item => item.RiskAssessmentId).IsUnique().HasDatabaseName(ReviewAssessmentIndex);
        });

        modelBuilder.Entity<FileComparison>(comparison =>
        {
            comparison.ToTable("file_comparisons");
            comparison.Property(item => item.Id).ValueGeneratedNever();
            comparison.Property(item => item.Threshold).HasPrecision(5, 4);
            comparison.HasOne<CustomerFile>().WithMany().HasForeignKey(item => item.CustomerFileId)
                .OnDelete(DeleteBehavior.Restrict);
            comparison.HasOne<RiskAssessment>().WithMany().HasForeignKey(item => item.RiskAssessmentId)
                .OnDelete(DeleteBehavior.Restrict);
            comparison.HasOne<ScreeningListVersion>().WithMany().HasForeignKey(item => item.ScreeningListId)
                .OnDelete(DeleteBehavior.Restrict);
            // One for each approval and list version.
            comparison.HasIndex(item => new { item.RiskAssessmentId, item.ScreeningListId }).IsUnique();
            comparison.OwnsMany(item => item.Hits, hit =>
            {
                hit.ToTable("file_comparison_hits");
                hit.WithOwner().HasForeignKey("FileComparisonId");
                hit.HasKey("FileComparisonId", nameof(ComparedHit.Reference));
                hit.Property(item => item.Reference).HasMaxLength(ScreeningEntry.MaxReferenceLength).UseCollation("C");
                hit.Property(item => item.SortedText).HasPrecision(5, 4);
                hit.Property(item => item.TokenAlignment).HasPrecision(5, 4);
            });
        });

        modelBuilder.Entity<FileClosure>(closure =>
        {
            closure.ToTable("file_closures");
            closure.Property(item => item.Id).ValueGeneratedNever();
            closure.HasOne<CustomerFile>().WithMany().HasForeignKey(item => item.CustomerFileId)
                .OnDelete(DeleteBehavior.Restrict);
            // A relationship ends once.
            closure.HasIndex(item => item.CustomerFileId).IsUnique().HasDatabaseName(ClosureFileIndex);
        });

        modelBuilder.Entity<FileErasure>(erasure =>
        {
            erasure.ToTable("file_erasures");
            // One for each file, and it stays.
            erasure.HasKey(item => item.CustomerFileId);
            erasure.HasOne<CustomerFile>().WithMany().HasForeignKey(item => item.CustomerFileId)
                .OnDelete(DeleteBehavior.Restrict);
            erasure.PrimitiveCollection(item => item.CaseIds);
        });

        modelBuilder.Entity<AuditEntry>(entry =>
        {
            entry.ToTable("audit_entries");
            entry.HasKey(item => item.Sequence);
            entry.Property(item => item.Sequence).ValueGeneratedNever();
            // An older release does not know the column and writes format 1.
            entry.Property(item => item.Format).HasDefaultValue(1);
            // The history of a file.
            entry.HasIndex(item => new { item.EntityId, item.Sequence });
            // One successor per entry, so the chain cannot fork.
            entry.HasIndex(item => item.PreviousHash).IsUnique();
        });
    }

    private sealed class CountryConverter() : ValueConverter<Country, string>(
        country => country.Code, code => Country.FromStored(code));

    private sealed class PersonNameConverter() : ValueConverter<PersonName, string>(
        name => name.Value, value => PersonName.FromStored(value));
}
