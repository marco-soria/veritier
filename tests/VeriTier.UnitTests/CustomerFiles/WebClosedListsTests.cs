using System.Reflection;
using System.Text.Json;
using VeriTier.Application.Cases;
using VeriTier.Application.Decisions;
using VeriTier.Application.Reviews;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Retention;
using VeriTier.Domain.Reviews;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.CustomerFiles;

public sealed class WebClosedListsTests
{
    [Fact]
    public void ClosedListsFile_ComparedWithDomain_HasTheSameCodes()
    {
        var expected = new Dictionary<string, IEnumerable<string>>
        {
            ["status"] = Enum.GetNames<CustomerFileStatus>(),
            ["reviewCaseStatus"] = Enum.GetNames<ReviewCaseStatus>(),
            // Of the lists, in Application.
            ["caseHits"] = Enum.GetNames<CaseHits>(),
            ["caseEnding"] = Enum.GetNames<CaseEnding>(),
            ["decisionState"] = Enum.GetNames<DecisionState>(),
            ["reviewStatus"] = Enum.GetNames<ReviewStatus>(),
            ["reviewReason"] = Enum.GetNames<ReviewReason>(),
            ["closureReason"] = Enum.GetNames<ClosureReason>(),
            ["erasureBasis"] = Enum.GetNames<ErasureBasis>(),
            ["hitFinding"] = Enum.GetNames<HitFinding>(),
            ["falsePositiveReason"] = Enum.GetNames<FalsePositiveReason>(),
            ["decisionKind"] = Enum.GetNames<DecisionKind>(),
            ["decisionReason"] = Enum.GetNames<DecisionReason>(),
            ["documentType"] = Enum.GetNames<DocumentType>(),
            ["occupation"] = Enum.GetNames<Occupation>(),
            ["expectedMonthlyVolumeUsd"] = Enum.GetNames<MonthlyVolume>(),
            ["sourceOfFunds"] = Enum.GetNames<SourceOfFunds>(),
            ["screeningEntryKind"] = Enum.GetNames<ScreeningEntryKind>(),
            ["hitStrength"] = Enum.GetNames<HitStrength>(),
            ["hitNovelty"] = Enum.GetNames<HitNovelty>(),
            ["dueDiligenceTier"] = Enum.GetNames<DueDiligenceTier>(),
            ["riskFactor"] = Enum.GetNames<RiskFactor>(),
            ["countryRisk"] = Enum.GetNames<CountryRisk>(),
            ["countryField"] = Enum.GetNames<CountryField>(),
            ["screeningOutcome"] = Enum.GetNames<ScreeningOutcome>(),
            ["yesOrNo"] = Enum.GetNames<YesOrNo>(),
            ["tierRule"] = Enum.GetNames<TierRule>(),
            ["auditAction"] = Enum.GetNames<AuditAction>(),
            ["auditCheckGroup"] = Enum.GetNames<AuditCheckGroup>(),
            ["auditFailure"] = ConstantsOf(typeof(AuditFailureCodes)),
            ["fieldCodes"] = ConstantsOf(typeof(FieldCodes)),
            ["countries"] = Country.Codes,
        };

        var actual = JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(ClosedListsPath()))!;

        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), actual.Keys.Order(StringComparer.Ordinal));
        foreach (var (list, codes) in expected)
        {
            Assert.Equal(codes.Order(StringComparer.Ordinal), actual[list].Order(StringComparer.Ordinal));
        }
    }

    private static IEnumerable<string> ConstantsOf(Type codes) =>
        codes.GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (string)field.GetRawConstantValue()!);

    private static string ClosedListsPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "VeriTier.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("VeriTier.slnx was not found.");
        }

        return Path.Combine(
            directory.FullName, "src", "frontend", "veritier-web", "src", "customerFiles", "closedLists.json");
    }
}
