using VeriTier.Application;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.RiskScoring;
using VeriTier.Application.Screening;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.CustomerFiles;

public sealed class UseCaseTests
{
    private static readonly DateTimeOffset _now = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero).AddTicks(1_234_567);
    private static readonly Actor _analyst = new(new Guid("00000000-0000-4000-8000-0000000000a1"), [Role.Analyst]);
    private static readonly Actor _other = new(new Guid("00000000-0000-4000-8000-0000000000a2"), [Role.Reviewer]);

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly Store _store = new();
    private readonly DocumentHasher _hasher = new(new byte[32]);

    [Fact]
    public async Task Create_Valid_SavesADraftWithItsPreparerAndOneFact()
    {
        var details = (await CreateAsync(Input())).Value;

        var file = Assert.Single(_store.Files);
        Assert.Equal((CustomerFileStatus.Draft, 1), (file.Status, file.Version));
        Assert.Equal([_analyst.UserId], file.Preparers.Select(preparer => preparer.UserId));
        // Cut to microseconds, as PostgreSQL returns it.
        Assert.Equal(_now.AddTicks(-7), details.CreatedAt);
        Assert.Equal(details.CreatedAt, details.UpdatedAt);
        Assert.Equal(
            new AuditFact(_now, _analyst, AuditAction.CustomerFileCreated, "CustomerFile", file.Id, null, "Draft"),
            Assert.Single(_store.Facts));
    }

    [Fact]
    public async Task Create_Empty_ReportsEveryFieldAsRequired()
    {
        var failure = Assert.IsType<InvalidFields>((await CreateAsync(new CustomerFileInput())).Failure);

        Assert.Equal(
            typeof(CustomerFileInput).GetProperties()
                .Select(property => char.ToLowerInvariant(property.Name[0]) + property.Name[1..]).Order(StringComparer.Ordinal),
            failure.Errors.Select(error => error.Field).Order(StringComparer.Ordinal));
        Assert.All(failure.Errors, error => Assert.Equal(FieldCodes.Required, error.Code));
        Assert.Empty(_store.Facts);
    }

    [Fact]
    public async Task Create_SameDocument_IsRefusedWithTheExistingId()
    {
        var first = (await CreateAsync(Input())).Value;

        var second = await CreateAsync(Input(number: "zz-123.456"));

        Assert.Equal(new DuplicateDocument(first.Id), second.Failure);
        Assert.Single(_store.Facts);
    }

    [Fact]
    public async Task Edit_TwiceBySomeoneElse_RecordsThemOnce()
    {
        var id = (await CreateAsync(Input())).Value.Id;

        await EditAsync(_other, id, Edit(1));
        var details = (await EditAsync(_other, id, Edit(2, givenName: "Yxwina"))).Value;

        Assert.Equal((3, "Yxwina"), (details.Version, details.GivenName));
        Assert.Equal([_analyst.UserId, _other.UserId], _store.Files[0].Preparers.Select(preparer => preparer.UserId));
        Assert.Equal(
            new AuditFact(_now, _other, AuditAction.CustomerFileEdited, "CustomerFile", id, "Draft", "Draft"),
            _store.Facts[^1]);
    }

    [Fact]
    public async Task Edit_NumberOmitted_KeepsTheStoredDocument()
    {
        var id = (await CreateAsync(Input())).Value.Id;
        var before = _store.Files[0].Document;

        Assert.Null((await EditAsync(_analyst, id, Edit(1))).Failure);

        Assert.Same(before, _store.Files[0].Document);
    }

    [Theory]
    [InlineData("NationalId", "PE")]
    [InlineData("Passport", "CL")]
    public async Task Edit_NumberOmittedWithAnotherTypeOrCountry_IsRefused(string type, string country)
    {
        var id = (await CreateAsync(Input())).Value.Id;

        var result = await EditAsync(_analyst, id, Edit(1, type: type, country: country));

        AssertField(result, "documentNumber", FieldCodes.Required);
        Assert.Equal(1, _store.Files[0].Version);
        Assert.Null((await EditAsync(_analyst, id, Edit(1, type: type, country: country, number: "ZZ123456"))).Failure);
    }

    [Fact]
    public async Task Edit_EmptyNumber_IsInvalidNotOmitted()
    {
        var id = (await CreateAsync(Input())).Value.Id;

        AssertField(await EditAsync(_analyst, id, Edit(1, number: "")), "documentNumber", FieldCodes.Invalid);
    }

    [Fact]
    public async Task Edit_MissingVersionOrPep_IsRequired()
    {
        AssertField(await EditAsync(_analyst, Guid.NewGuid(), Edit(null)), "version", FieldCodes.Required);
        AssertField(
            await EditAsync(_analyst, Guid.NewGuid(), Edit(1, pep: null)), "isPoliticallyExposed", FieldCodes.Required);
    }

    [Fact]
    public async Task Edit_UnknownStaleOrDuplicate_IsRefusedWithoutAFact()
    {
        var first = (await CreateAsync(Input())).Value.Id;
        var second = (await CreateAsync(Input(number: "ZZ999999"))).Value.Id;

        Assert.IsType<CustomerFileNotFound>((await EditAsync(_analyst, Guid.NewGuid(), Edit(1))).Failure);
        Assert.IsType<StaleVersion>((await EditAsync(_analyst, first, Edit(2))).Failure);
        Assert.Equal(new DuplicateDocument(first), (await EditAsync(_analyst, second, Edit(1, number: "ZZ123456"))).Failure);
        Assert.Null((await EditAsync(_analyst, first, Edit(1, number: "ZZ123456"))).Failure);
        Assert.Equal(3, _store.Facts.Count);
    }

    [Theory]
    [InlineData(CustomerFileStatus.Submitted)]
    [InlineData(CustomerFileStatus.Approved)]
    [InlineData(CustomerFileStatus.Rejected)]
    public async Task Edit_NotEditable_IsRefusedAndChangesNothing(CustomerFileStatus status)
    {
        var first = (await CreateAsync(Input())).Value.Id;
        await CreateAsync(Input(number: "ZZ999999"));
        var file = _store.Files[0];
        typeof(CustomerFile).GetProperty(nameof(CustomerFile.Status))!.SetValue(file, status);

        Assert.IsType<StaleVersion>((await EditAsync(_other, first, Edit(2))).Failure);
        Assert.IsType<NotADraft>((await EditAsync(_other, first, Edit(1, givenName: "Yxwina"))).Failure);
        // Not asked for a number, and not told about another file: no correction would help.
        Assert.IsType<NotADraft>((await EditAsync(_other, first, Edit(1, country: "CL"))).Failure);
        Assert.IsType<NotADraft>((await EditAsync(_other, first, Edit(1, number: "ZZ999999"))).Failure);

        Assert.Throws<InvalidOperationException>(() => file.Edit(file.Person, file.Document, file.Risk, _other, _now));
        Assert.Equal((1, "Zyxwina"), (file.Version, file.Person.GivenName.Value));
        Assert.Equal([_analyst.UserId], file.Preparers.Select(preparer => preparer.UserId));
        Assert.Equal(2, _store.Facts.Count);
    }

    [Theory]
    [InlineData(CustomerFileStatus.InformationRequested)]
    [InlineData(CustomerFileStatus.InReview)]
    public async Task Edit_SentBackOrInReview_KeepsTheState(CustomerFileStatus status)
    {
        var id = (await CreateAsync(Input())).Value.Id;
        typeof(CustomerFile).GetProperty(nameof(CustomerFile.Status))!.SetValue(_store.Files[0], status);

        Assert.Equal(status.ToString(), (await EditAsync(_other, id, Edit(1))).Value.Status);

        Assert.Equal((status.ToString(), status.ToString()), (_store.Facts[^1].StateBefore, _store.Facts[^1].StateAfter));
    }

    [Theory]
    [InlineData("\u02BC", "\u3164", true)]
    [InlineData("\u02BC", "Testperson", false)]
    public async Task Create_NamesWithNothingToCompare_AreInvalidTogether(string given, string family, bool refused)
    {
        var input = new CustomerFileInput { GivenName = given, FamilyName = family };

        var failure = Assert.IsType<InvalidFields>((await CreateAsync(input)).Failure);

        Assert.Equal(
            refused ? ["givenName", "familyName"] : [],
            failure.Errors.Where(error => error.Code == FieldCodes.Invalid).Select(error => error.Field));
    }

    [Fact]
    public async Task ToString_TypesWithPersonalValues_ShowNone()
    {
        string[] personal = ["Zyxwina", "Testperson", "1990", "ZZ", "3456", "PE", "BR", "Retired", "Pension", "Under1000"];
        var input = Input();
        var edit = Edit(1, number: "ZZ123456");
        var details = (await CreateAsync(input)).Value;
        var file = _store.Files[0];
        var item = new CustomerFileListItem
        {
            Id = details.Id,
            Status = details.Status,
            GivenName = details.GivenName,
            FamilyName = details.FamilyName,
            Tier = details.Tier,
            Points = details.Points,
            CreatedAt = details.CreatedAt,
            UpdatedAt = details.UpdatedAt,
        };
        object[] carriers =
        [
            input, edit, ValidatedInput.From(input, _now), ValidatedInput.From(input, _now).Value, details, item,
            new ListPage<CustomerFileListItem>([item], null, 1), SearchText.Parse("Zyxwina").Value,
            new CustomerFileListInput { Text = "Zyxwina" }, file, file.Person, file.Person.GivenName, file.Person.Nationality,
            file.Document, file.Risk, DocumentNumber.Parse("n", "ZZ123456").Value, PersonName.Parse("n", "Zyxwina"),
        ];

        Assert.All(carriers, carrier => Assert.All(
            personal, value => Assert.DoesNotContain(value, carrier.ToString()!, StringComparison.Ordinal)));
    }

    [Fact]
    public void CustomerFileTypes_All_AreNotRecords()
    {
        // The compiler gives every record this method. New types in these namespaces are covered without being listed.
        var records = new[] { typeof(CustomerFile), typeof(CustomerFileDetails), typeof(ScreeningEntry), typeof(ScreeningListSummary) }
            .SelectMany(type => type.Assembly.GetTypes().Where(other => other.Namespace == type.Namespace))
            .Where(type => type.GetMethod("<Clone>$") is not null);

        Assert.Empty(records);
        Assert.All(
            new[] { typeof(RiskAssessment), typeof(RiskContribution), typeof(AssessmentDetails), typeof(ContributionItem), typeof(HitItem) },
            type => Assert.Null(type.GetMethod("<Clone>$")));
    }

    private static CustomerFileInput Input(string? number = "ZZ123456") => new()
    {
        GivenName = "Zyxwina",
        FamilyName = "Testperson",
        DateOfBirth = "1990-02-03",
        Nationality = "PE",
        CountryOfResidence = "BR",
        DocumentType = "Passport",
        DocumentIssuingCountry = "PE",
        DocumentNumber = number,
        Occupation = "Retired",
        ExpectedMonthlyVolumeUsd = "Under1000",
        SourceOfFunds = "Pension",
        IsPoliticallyExposed = false,
    };

    private static CustomerFileEdit Edit(
        int? version, string givenName = "Zyxwina", string type = "Passport", string country = "PE", string? number = null,
        bool? pep = true) => new()
        {
            Version = version,
            GivenName = givenName,
            FamilyName = "Testperson",
            DateOfBirth = "1990-02-03",
            Nationality = "PE",
            CountryOfResidence = "BR",
            DocumentType = type,
            DocumentIssuingCountry = country,
            DocumentNumber = number,
            Occupation = "Retired",
            ExpectedMonthlyVolumeUsd = "Under1000",
            SourceOfFunds = "Pension",
            IsPoliticallyExposed = pep,
        };

    private static void AssertField(Result<CustomerFileDetails> result, string field, string code) =>
        Assert.Equal(new FieldError(field, code), Assert.Single(Assert.IsType<InvalidFields>(result.Failure).Errors));

    private Task<Result<CustomerFileDetails>> CreateAsync(CustomerFileInput input) =>
        new CreateCustomerFile(_store, _store, _hasher, new FixedClock()).ExecuteAsync(_analyst, input, _cancellationToken);

    private Task<Result<CustomerFileDetails>> EditAsync(Actor actor, Guid id, CustomerFileEdit input) =>
        new EditCustomerFile(_store, _store, _hasher, new FixedClock()).ExecuteAsync(actor, id, input, _cancellationToken);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => _now;
    }

    /// <summary>Both command ports in memory. What the database adds is tested on PostgreSQL.</summary>
    private sealed class Store : ICustomerFileRepository, IUnitOfWork
    {
        public List<CustomerFile> Files { get; } = [];

        public List<AuditFact> Facts { get; } = [];

        public Task<CustomerFile?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Files.Find(file => file.Id == id));

        public Task<Guid?> FindIdByFingerprintAsync(byte[] fingerprint, CancellationToken cancellationToken) =>
            Task.FromResult(Files.Find(file => file.Document.Fingerprint.AsSpan().SequenceEqual(fingerprint))?.Id);

        public void Add(CustomerFile file) => Files.Add(file);

        public Task<CommitOutcome> CommitIfAsync(
            Func<CancellationToken, Task<bool>> condition, AuditFact fact, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommitOutcome> CommitAsync(AuditFact fact, CancellationToken cancellationToken, params AuditFact[] more)
        {
            Facts.AddRange([fact, .. more]);
            return Task.FromResult(CommitOutcome.Saved);
        }
    }
}
