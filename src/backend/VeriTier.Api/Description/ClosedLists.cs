using System.Reflection;
using VeriTier.Api.Endpoints;
using VeriTier.Application;
using VeriTier.Application.Audit;
using VeriTier.Application.Cases;
using VeriTier.Application.Comparisons;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.Decisions;
using VeriTier.Application.Retention;
using VeriTier.Application.Reviews;
using VeriTier.Application.RiskScoring;
using VeriTier.Application.Screening;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Retention;
using VeriTier.Domain.Reviews;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Api.Description;

internal sealed record ClosedValues(string Name, IReadOnlyList<string> Values);

/// <summary>
/// Which closed list a text of a request or an answer belongs to. The types say only "text", so that a bad value gets its field code
/// and Application needs no attributes. A test fails for a text that is neither here nor known as free.
/// </summary>
internal static class ClosedLists
{
    // By the name of the property, or by its class and name where that name means something else.
    private static readonly Dictionary<string, ClosedValues> _lists = new(StringComparer.Ordinal)
    {
        ["status"] = Of<CustomerFileStatus>(),
        [$"{nameof(ReviewCaseListInput)}.status"] = Of<ReviewCaseStatus>(),
        [$"{nameof(ReviewCaseListItem)}.status"] = Of<ReviewCaseStatus>(),
        [$"{nameof(ReviewCaseDetails)}.status"] = Of<ReviewCaseStatus>(),
        [$"{nameof(ReviewCaseState)}.status"] = Of<ReviewCaseStatus>(),
        [$"{nameof(ReviewListInput)}.status"] = Of<ReviewStatus>(),
        ["fileStatus"] = Of<CustomerFileStatus>(),
        ["tier"] = Of<DueDiligenceTier>(),
        ["lowestTier"] = Of<DueDiligenceTier>(),
        ["order"] = Of<ListOrder>(),
        [$"{nameof(ReviewCaseListInput)}.hits"] = Of<CaseHits>(),
        ["state"] = Of<DecisionState>(),
        ["ending"] = Of<CaseEnding>(),
        ["caseOutcome"] = Of<ReviewOutcome>(),
        ["outcome"] = Of<ReviewOutcome>(),
        ["finding"] = Of<HitFinding>(),
        ["strength"] = Of<HitStrength>(),
        ["novelty"] = Of<HitNovelty>(),
        ["kind"] = Of<ScreeningEntryKind>(),
        [$"{nameof(DecisionInput)}.kind"] = Of<DecisionKind>(),
        [$"{nameof(DecisionItem)}.kind"] = Of<DecisionKind>(),
        [$"{nameof(DecisionEndpoints.DecisionOptionResponse)}.kind"] = Of<DecisionKind>(),
        [$"{nameof(DecisionInput)}.reason"] = Of<DecisionReason>(),
        [$"{nameof(DecisionItem)}.reason"] = Of<DecisionReason>(),
        [$"{nameof(DecisionEndpoints.DecisionOptionResponse)}.reasons"] = Of<DecisionReason>(),
        [$"{nameof(StartReviewInput)}.reason"] = Of<ReviewReason>(),
        [$"{nameof(CurrentReview)}.reason"] = Of<ReviewReason>(),
        [$"{nameof(ReviewEndpoints.ReviewOptionsResponse)}.reasons"] = Of<ReviewReason>(),
        [$"{nameof(CloseInput)}.reason"] = Of<ClosureReason>(),
        [$"{nameof(ClosingItem)}.reason"] = Of<ClosureReason>(),
        [$"{nameof(FindingInput)}.reason"] = Of<FalsePositiveReason>(),
        [$"{nameof(ReviewCaseHit)}.reason"] = Of<FalsePositiveReason>(),
        [$"{nameof(DecisionEndpoints.DecisionOptionResponse)}.refusal"] = Codes(
            "DecisionRefusal", new NotSubmitted(), new CaseNotFinished(), new ReadOnlyUser(), new PreparedByYou(), new WorkedByYou(),
            new NeedsReviewer(), new SanctionsMatch()),
        [$"{nameof(ReviewEndpoints.ReviewOptionsResponse)}.refusal"] = Codes("ReviewRefusal", new NotApproved(), new ReadOnlyUser()),
        ["nationality"] = Countries(),
        ["nationalities"] = Countries(),
        ["countryOfResidence"] = Countries(),
        ["documentIssuingCountry"] = Countries(),
        [$"{nameof(PolicyCountryItem)}.code"] = Countries(),
        [$"{nameof(PolicyCountryItem)}.risk"] = Of<CountryRisk>(),
        ["documentType"] = Of<DocumentType>(),
        ["occupation"] = Of<Occupation>(),
        ["expectedMonthlyVolumeUsd"] = Of<MonthlyVolume>(),
        ["sourceOfFunds"] = Of<SourceOfFunds>(),
        ["factor"] = Of<RiskFactor>(),
        ["value"] = new("RiskFactorValue", [.. RiskPolicy.Factors.SelectMany(factor => factor.Values).Select(value => value.Value).Distinct()]),
        ["causes"] = Of<CountryField>(),
        [$"{nameof(AssessmentDetails)}.rules"] = Of<TierRule>(),
        ["rule"] = Of<TierRule>(),
        ["roles"] = Of<Role>(),
        ["by"] = Of<AuditAuthor>(),
        ["action"] = Of<AuditAction>(),
        ["stateBefore"] = new("AuditState", [.. AuditEntryItem.KnownStates]),
        ["stateAfter"] = new("AuditState", [.. AuditEntryItem.KnownStates]),
        ["subject"] = Of<AuditSubject>(),
        ["group"] = Of<AuditCheckGroup>(),
        [$"{nameof(AuditFailureItem)}.code"] = Constants(typeof(AuditFailureCodes), "AuditFailureCode"),
        ["basis"] = Of<ErasureBasis>(),
    };

    public static IEnumerable<ClosedValues> All => _lists.Values.Append(FieldErrors).DistinctBy(list => list.Name);

    public static ClosedValues FieldErrors { get; } = Constants(typeof(FieldCodes), "FieldCode");

    /// <param name="type">The name of the class.</param>
    /// <param name="property">As in JSON.</param>
    public static ClosedValues? Find(string type, string property) =>
        _lists.GetValueOrDefault($"{type}.{property}") ?? _lists.GetValueOrDefault(property);

    private static ClosedValues Of<T>()
        where T : struct, Enum => new(typeof(T).Name, Enum.GetNames<T>());

    private static ClosedValues Countries() => new(nameof(Country), [.. Country.Codes.Order(StringComparer.Ordinal)]);

    private static ClosedValues Codes(string name, params Failure[] failures) => new(name, [.. failures.Select(Problems.CodeOf)]);

    private static ClosedValues Constants(Type codes, string name) => new(
        name, [.. codes.GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (string)field.GetRawConstantValue()!)]);
}
