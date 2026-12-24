using VeriTier.Domain.Decisions;
using VeriTier.Domain.Retention;
using VeriTier.Domain.Reviews;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Domain.CustomerFiles;

// Classes, not records: a record's ToString() prints every member, and these hold personal values.

/// <summary>An individual's onboarding record. A saved file is always complete and valid.</summary>
public sealed class CustomerFile
{
    private readonly List<Preparer> _preparers = [];
    private PersonalDetails? _person;
    private IdentityDocument? _document;
    private DeclaredRiskData? _risk;

    private CustomerFile()
    {
    }

    public Guid Id { get; private init; }

    public CustomerFileStatus Status { get; private set; }

    /// <summary>Goes up by one with every edit, submission, decision, start of a review, closing and erasure. Each names the version its author saw.</summary>
    public int Version { get; private set; }

    /// <exception cref="InvalidOperationException">The file was erased. The same goes for the other two parts.</exception>
    public PersonalDetails Person { get => _person ?? throw Erased(); private set => _person = value; }

    public IdentityDocument Document { get => _document ?? throw Erased(); private set => _document = value; }

    public DeclaredRiskData Risk { get => _risk ?? throw Erased(); private set => _risk = value; }

    public DateTimeOffset CreatedAt { get; private init; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>
    /// The tier and the points of the newest submission, which the assessment explains. Null in a draft. They stay while the
    /// file waits for information or is in review.
    /// </summary>
    public DueDiligenceTier? Tier { get; private set; }

    public int? Points { get; private set; }

    public Guid? SubmittedBy { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }

    /// <summary>
    /// What the newest decision gave: only an approval gives one. It stays during a review and after the next submission, until
    /// the next decision (ADR-0020).
    /// </summary>
    public DateOnly? NextReviewOn { get; private set; }

    /// <summary>Everyone who created, edited or submitted the file or started a review of it. None of them may decide on it (ADR-0004).</summary>
    public IReadOnlyCollection<Preparer> Preparers => _preparers;

    public static CustomerFile Create(
        Guid id, PersonalDetails person, IdentityDocument document, DeclaredRiskData risk, Actor actor, DateTimeOffset now)
    {
        var file = new CustomerFile
        {
            Id = id,
            Status = CustomerFileStatus.Draft,
            Version = 1,
            Person = person,
            Document = document,
            Risk = risk,
            CreatedAt = StoredTime.Cut(now),
            UpdatedAt = StoredTime.Cut(now),
        };
        file.RecordPreparer(actor);
        return file;
    }

    /// <summary>
    /// The stored document, for an edit without a number. Type and issuing country must be unchanged: the fingerprint
    /// covers all three, and the number is not kept to compute it again.
    /// </summary>
    public Result<IdentityDocument> KeepDocument(string numberField, DocumentType type, Country issuingCountry) =>
        Document.Type == type && Document.IssuingCountry.Code == issuingCountry.Code
            ? Document
            : new InvalidFields(numberField, FieldCodes.Required);

    /// <summary>Only a draft, a file that was sent back and one in review can be edited and submitted.</summary>
    public bool IsEditable => Status is
        CustomerFileStatus.Draft or CustomerFileStatus.InformationRequested or CustomerFileStatus.InReview;

    /// <summary>Replaces every field and keeps the state.</summary>
    /// <exception cref="InvalidOperationException">The file is not editable: the caller did not check it.</exception>
    public void Edit(
        PersonalDetails person, IdentityDocument document, DeclaredRiskData risk, Actor actor, DateTimeOffset now)
    {
        if (!IsEditable)
        {
            throw new InvalidOperationException("The customer file cannot be edited in this state.");
        }

        Person = person;
        Document = document;
        Risk = risk;
        Version++;
        UpdatedAt = StoredTime.Cut(now);
        RecordPreparer(actor);
    }

    /// <summary>Hands the file over with the tier of its assessment. Whoever submits becomes a preparer.</summary>
    /// <exception cref="InvalidOperationException">The file is not editable, or the assessment is of another file.</exception>
    public void Submit(RiskAssessment assessment, Actor actor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        if (!IsEditable)
        {
            throw new InvalidOperationException("The customer file cannot be submitted in this state.");
        }

        if (assessment.CustomerFileId != Id)
        {
            throw new InvalidOperationException("The assessment belongs to another customer file.");
        }

        Status = CustomerFileStatus.Submitted;
        Tier = assessment.Tier;
        Points = assessment.Points;
        SubmittedBy = actor.UserId;
        SubmittedAt = StoredTime.Cut(now);
        Version++;
        UpdatedAt = StoredTime.Cut(now);
        RecordPreparer(actor);
    }

    /// <summary>Only <see cref="CustomerFileDecision.Decide"/> calls it, after the rule.</summary>
    internal void Decide(CustomerFileDecision decision)
    {
        Status = CustomerFileDecision.StatusAfter(decision.Kind);
        NextReviewOn = decision.NextReviewOn;
        Version++;
        UpdatedAt = decision.DecidedAt;
    }

    /// <summary>Only <see cref="FileReview.Start"/> calls it, after the rule. Whoever starts a review becomes a preparer.</summary>
    internal void StartReview(FileReview review, Actor actor)
    {
        Status = CustomerFileStatus.InReview;
        Version++;
        UpdatedAt = review.StartedAt;
        RecordPreparer(actor);
    }

    /// <summary>Only <see cref="FileClosure.Close"/> calls it, after the rule. It prepares nothing, so it makes no preparer.</summary>
    internal void Close(FileClosure closure)
    {
        Status = CustomerFileStatus.Closed;
        Version++;
        UpdatedAt = closure.ClosedAt;
    }

    /// <summary>
    /// Only <see cref="FileErasure.Erase"/> calls it, after the rule. The preparers and who submitted stay: the audit check compares
    /// them, and they are not the customer.
    /// </summary>
    internal void Erase(FileErasure erasure)
    {
        (_person, _document, _risk) = (null, null, null);
        (Tier, Points, NextReviewOn) = (null, null, null);
        Status = CustomerFileStatus.Erased;
        Version++;
        UpdatedAt = erasure.ErasedAt;
    }

    private static InvalidOperationException Erased() => new("The customer file has no data: it was erased.");

    private void RecordPreparer(Actor actor)
    {
        if (_preparers.TrueForAll(preparer => preparer.UserId != actor.UserId))
        {
            _preparers.Add(new Preparer(actor.UserId));
        }
    }
}

public sealed class Preparer(Guid userId)
{
    public Guid UserId { get; private init; } = userId;
}

public sealed class PersonalDetails(
    PersonName givenName, PersonName familyName, DateOnly dateOfBirth, Country nationality, Country countryOfResidence)
{
    public PersonName GivenName { get; private init; } = givenName;

    public PersonName FamilyName { get; private init; } = familyName;

    public DateOnly DateOfBirth { get; private init; } = dateOfBirth;

    public Country Nationality { get; private init; } = nationality;

    public Country CountryOfResidence { get; private init; } = countryOfResidence;
}

/// <summary>The document without its number (ADR-0009).</summary>
public sealed class IdentityDocument(DocumentType type, Country issuingCountry, byte[] fingerprint, string last4)
{
    public DocumentType Type { get; private init; } = type;

    public Country IssuingCountry { get; private init; } = issuingCountry;

#pragma warning disable CA1819 // The bytes as PostgreSQL stores them.
    public byte[] Fingerprint { get; private init; } = fingerprint;
#pragma warning restore CA1819

    public string Last4 { get; private init; } = last4;
}

public sealed class DeclaredRiskData(
    Occupation occupation, MonthlyVolume expectedMonthlyVolume, SourceOfFunds sourceOfFunds, bool isPoliticallyExposed)
{
    public Occupation Occupation { get; private init; } = occupation;

    public MonthlyVolume ExpectedMonthlyVolume { get; private init; } = expectedMonthlyVolume;

    public SourceOfFunds SourceOfFunds { get; private init; } = sourceOfFunds;

    public bool IsPoliticallyExposed { get; private init; } = isPoliticallyExposed;
}
