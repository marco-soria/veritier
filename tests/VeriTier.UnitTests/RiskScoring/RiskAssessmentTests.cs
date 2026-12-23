using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.RiskScoring;

public sealed class RiskAssessmentTests
{
    private static readonly Guid _id = new("00000000-0000-4000-8000-0000000000d1");

    // The examples of Brief #08.
    [Theory]
    [InlineData(Occupation.Retired, MonthlyVolume.Under1000, SourceOfFunds.Pension, 0, DueDiligenceTier.Simplified)]
    [InlineData(Occupation.SelfEmployed, MonthlyVolume.From5000To19999, SourceOfFunds.BusinessIncome, 35, DueDiligenceTier.Standard)]
    [InlineData(Occupation.CashIntensiveTrade, MonthlyVolume.From20000, SourceOfFunds.BusinessIncome, 65, DueDiligenceTier.Enhanced)]
    [InlineData(Occupation.NotEmployed, MonthlyVolume.From20000, SourceOfFunds.Inheritance, 70, DueDiligenceTier.Enhanced)]
    // On each band, with the closest files below it.
    [InlineData(Occupation.PublicSector, MonthlyVolume.From5000To19999, SourceOfFunds.Savings, 25, DueDiligenceTier.Simplified)]
    [InlineData(Occupation.Retired, MonthlyVolume.From20000, SourceOfFunds.Pension, 30, DueDiligenceTier.Standard)]
    [InlineData(Occupation.BusinessOwner, MonthlyVolume.From20000, SourceOfFunds.BusinessIncome, 55, DueDiligenceTier.Standard)]
    [InlineData(Occupation.BusinessOwner, MonthlyVolume.From20000, SourceOfFunds.Inheritance, 60, DueDiligenceTier.Enhanced)]
    public void Assess_DeclaredData_GivesPointsAndTier(
        Occupation occupation, MonthlyVolume volume, SourceOfFunds funds, int points, DueDiligenceTier tier)
    {
        var assessment = Assess(SyntheticCustomer.File(occupation, volume, funds));

        Assert.Equal((points, tier), (assessment.Points, assessment.Tier));
        Assert.Empty(assessment.Rules);
    }

    [Fact]
    public void Assess_Contributions_AreEveryFactorInOrderAndAddUp()
    {
        var file = SyntheticCustomer.File(
            Occupation.Student, MonthlyVolume.From5000To19999, SourceOfFunds.FamilySupport, true, "PE", "XV", "XY");
        var run = SyntheticCustomer.Run(file, weak: 1);

        var assessment = RiskAssessment.Assess(_id, file, run, SyntheticCustomer.Now);

        Assert.Equal(
            [
                "0 Occupation Student 5",
                "1 ExpectedMonthlyVolume From5000To19999 15",
                "2 SourceOfFunds FamilySupport 10",
                "3 VolumeDoesNotFitOccupation Yes 15",
                "4 CountryRisk High 30",
                "5 LivesOutsideNationality Yes 5",
                "6 PoliticallyExposed Yes 30",
                "7 Screening OnlyWeakHits 15",
            ],
            assessment.Contributions.Select(item => $"{item.Position} {item.Factor} {item.Value} {item.Points}"));
        Assert.Equal(125, assessment.Points);
        Assert.Equal((_id, file.Id, run.Id, 1), (assessment.Id, assessment.CustomerFileId, assessment.ScreeningRunId, assessment.PolicyVersion));
        Assert.Equal(8, Assess(SyntheticCustomer.File()).Contributions.Count(item => item.Points == 0));
    }

    [Theory]
    [InlineData(Occupation.Student, MonthlyVolume.Under1000, false)]
    [InlineData(Occupation.Student, MonthlyVolume.From1000To4999, false)]
    [InlineData(Occupation.Student, MonthlyVolume.From5000To19999, true)]
    [InlineData(Occupation.Student, MonthlyVolume.From20000, true)]
    [InlineData(Occupation.NotEmployed, MonthlyVolume.Under1000, false)]
    [InlineData(Occupation.NotEmployed, MonthlyVolume.From1000To4999, false)]
    [InlineData(Occupation.NotEmployed, MonthlyVolume.From5000To19999, true)]
    [InlineData(Occupation.NotEmployed, MonthlyVolume.From20000, true)]
    [InlineData(Occupation.Retired, MonthlyVolume.From20000, false)]
    [InlineData(Occupation.Salaried, MonthlyVolume.From20000, false)]
    public void Assess_VolumeAndOccupation_FitOrNot(Occupation occupation, MonthlyVolume volume, bool mismatch) =>
        Assert.Equal(
            mismatch ? ("Yes", 15) : ("No", 0),
            Find(Assess(SyntheticCustomer.File(occupation, volume)), RiskFactor.VolumeDoesNotFitOccupation));

    [Theory]
    [InlineData("PE", "PE", "PE", "Standard", 0, "")]
    [InlineData("XV", "PE", "PE", "Increased", 15, "Nationality")]
    [InlineData("PE", "XV", "PE", "Increased", 15, "CountryOfResidence")]
    [InlineData("PE", "PE", "XV", "Increased", 15, "DocumentIssuingCountry")]
    [InlineData("XY", "PE", "PE", "High", 30, "Nationality")]
    [InlineData("PE", "XY", "PE", "High", 30, "CountryOfResidence")]
    [InlineData("PE", "PE", "XY", "High", 30, "DocumentIssuingCountry")]
    [InlineData("XV", "XY", "PE", "High", 30, "CountryOfResidence")]
    [InlineData("XY", "XV", "XY", "High", 30, "Nationality,DocumentIssuingCountry")]
    [InlineData("XV", "XV", "XV", "Increased", 15, "Nationality,CountryOfResidence,DocumentIssuingCountry")]
    public void Assess_CountryRisk_IsTheHighestWithTheFieldsThatCauseIt(
        string nationality, string residence, string issuing, string risk, int points, string causes)
    {
        var assessment = Assess(SyntheticCustomer.File(nationality: nationality, residence: residence, issuingCountry: issuing));

        Assert.Equal((risk, points), Find(assessment, RiskFactor.CountryRisk));
        Assert.Equal(causes, string.Join(',', assessment.Contributions.SelectMany(item => item.Causes)));
        Assert.Equal(risk == "High", assessment.Rules.Contains(TierRule.HighRiskCountry));
        // The country itself is nowhere in the result.
        Assert.DoesNotContain(assessment.Contributions, item => Country.Codes.Contains(item.Value));
    }

    [Theory]
    [InlineData("PE", "PE", 0)]
    [InlineData("PE", "CL", 5)]
    public void Assess_LivesOutsideNationality_AddsPoints(string nationality, string residence, int points) =>
        Assert.Equal(
            points,
            Find(Assess(SyntheticCustomer.File(nationality: nationality, residence: residence)), RiskFactor.LivesOutsideNationality).Points);

    [Theory]
    [InlineData(false, "PE", 0, 0, 0, DueDiligenceTier.Simplified, "")]
    [InlineData(true, "PE", 0, 0, 30, DueDiligenceTier.Enhanced, "DeclaredPep")]
    [InlineData(false, "XY", 0, 0, 30, DueDiligenceTier.Enhanced, "HighRiskCountry")]
    [InlineData(false, "XV", 0, 0, 15, DueDiligenceTier.Simplified, "")]
    [InlineData(false, "PE", 1, 0, 35, DueDiligenceTier.Enhanced, "StrongHit")]
    [InlineData(false, "PE", 0, 1, 15, DueDiligenceTier.Standard, "WeakHit")]
    [InlineData(false, "PE", 0, 3, 15, DueDiligenceTier.Standard, "WeakHit")]
    [InlineData(false, "PE", 1, 2, 35, DueDiligenceTier.Enhanced, "StrongHit,WeakHit")]
    [InlineData(true, "XY", 1, 1, 95, DueDiligenceTier.Enhanced, "DeclaredPep,HighRiskCountry,StrongHit,WeakHit")]
    public void Assess_Rules_RaiseTheTierWhateverThePoints(
        bool pep, string issuing, int strong, int weak, int points, DueDiligenceTier tier, string rules)
    {
        var file = SyntheticCustomer.File(pep: pep, issuingCountry: issuing);

        var assessment = RiskAssessment.Assess(_id, file, SyntheticCustomer.Run(file, strong, weak), SyntheticCustomer.Now);

        Assert.Equal((points, tier, rules), (assessment.Points, assessment.Tier, string.Join(',', assessment.Rules)));
    }

    [Fact]
    public void Assess_WeakHitOnAnEnhancedFile_DoesNotLowerIt()
    {
        var file = SyntheticCustomer.File(Occupation.CashIntensiveTrade, MonthlyVolume.From20000, SourceOfFunds.BusinessIncome);

        var assessment = RiskAssessment.Assess(_id, file, SyntheticCustomer.Run(file, weak: 1), SyntheticCustomer.Now);

        Assert.Equal((80, DueDiligenceTier.Enhanced), (assessment.Points, assessment.Tier));
    }

    [Fact]
    public void Assess_RunOfAnotherFile_Throws()
    {
        var other = SyntheticCustomer.File(id: "00000000-0000-4000-8000-0000000000f2");

        Assert.Throws<InvalidOperationException>(
            () => RiskAssessment.Assess(_id, SyntheticCustomer.File(), SyntheticCustomer.Run(other), SyntheticCustomer.Now));
    }

    [Fact]
    public void Screen_Run_KeepsTheVersionsAndWhatExplainsEachHit()
    {
        var file = SyntheticCustomer.File();
        var list = SyntheticCustomer.List(strong: 1, weak: 1);

        var run = ScreeningRun.Screen(_id, file, list, SyntheticCustomer.Now.AddTicks(7));

        Assert.Equal((file.Id, list.Id, 7, NameMatching.RuleVersion, 0.88m, SyntheticCustomer.Now),
            (run.CustomerFileId, run.ScreeningListId, run.ListNumber, run.RuleVersion, run.Threshold, run.RanAt));
        Assert.Equal(
            ["STRONG-1 1 1 1 True False Strong", "WEAK-1 0 1 1 False False Weak"],
            run.Hits.Select(hit =>
                $"{hit.Reference} {hit.NameIndex} {hit.SortedText:0.##} {hit.TokenAlignment:0.##} {hit.SameDateOfBirth} {hit.SameNationality} {hit.Strength}"));
    }

    [Fact]
    public void Submit_Draft_KeepsTheTierAndRecordsWhoAndWhen()
    {
        var file = SyntheticCustomer.File(pep: true);
        var submitter = new Actor(new Guid("00000000-0000-4000-8000-0000000000a2"), [Role.Reviewer]);
        var now = SyntheticCustomer.Now.AddDays(1);

        file.Submit(Assess(file), submitter, now.AddTicks(7));

        Assert.Equal((CustomerFileStatus.Submitted, 2, DueDiligenceTier.Enhanced, 30), (file.Status, file.Version, file.Tier, file.Points));
        Assert.Equal((submitter.UserId, now, now), (file.SubmittedBy, file.SubmittedAt, file.UpdatedAt));
        Assert.Equal([SyntheticCustomer.Analyst.UserId, submitter.UserId], file.Preparers.Select(preparer => preparer.UserId));
        Assert.Throws<InvalidOperationException>(() => file.Submit(Assess(file), submitter, now));
    }

    [Fact]
    public void Submit_AssessmentOfAnotherFile_Throws()
    {
        var other = Assess(SyntheticCustomer.File(id: "00000000-0000-4000-8000-0000000000f2"));
        var file = SyntheticCustomer.File();

        Assert.Throws<InvalidOperationException>(() => file.Submit(other, SyntheticCustomer.Analyst, SyntheticCustomer.Now));
        Assert.True(file.IsEditable);
    }

    private static RiskAssessment Assess(CustomerFile file) =>
        RiskAssessment.Assess(_id, file, SyntheticCustomer.Run(file), SyntheticCustomer.Now);

    private static (string Value, int Points) Find(RiskAssessment assessment, RiskFactor factor)
    {
        var contribution = assessment.Contributions.Single(item => item.Factor == factor);
        return (contribution.Value, contribution.Points);
    }
}
