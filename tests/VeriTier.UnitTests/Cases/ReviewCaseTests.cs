using VeriTier.Domain;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.Cases;

public sealed class ReviewCaseTests
{
    private static readonly DateTimeOffset _now = SyntheticCustomer.Now;
    private static readonly Actor _analyst = SyntheticCustomer.Analyst;
    private static readonly Actor _reviewer = new(new Guid("00000000-0000-4000-8000-0000000000a2"), [Role.Reviewer]);

    public static TheoryData<ReviewCaseStatus> AllButOpen => [.. Enum.GetValues<ReviewCaseStatus>().Except([ReviewCaseStatus.Open])];

    public static TheoryData<ReviewCaseStatus> AllButInProgress =>
        [.. Enum.GetValues<ReviewCaseStatus>().Except([ReviewCaseStatus.InProgress])];

    [Theory]
    // Volume and funds give the points: 0, 45 and 60 with this occupation.
    [InlineData(0, 0, MonthlyVolume.Under1000, SourceOfFunds.Pension, false, DueDiligenceTier.Simplified, false)]
    [InlineData(0, 0, MonthlyVolume.From20000, SourceOfFunds.PropertySale, false, DueDiligenceTier.Standard, false)]
    [InlineData(0, 0, MonthlyVolume.From20000, SourceOfFunds.PropertySale, true, DueDiligenceTier.Enhanced, true)]
    [InlineData(0, 1, MonthlyVolume.Under1000, SourceOfFunds.Pension, false, DueDiligenceTier.Standard, true)]
    [InlineData(0, 1, MonthlyVolume.From20000, SourceOfFunds.PropertySale, false, DueDiligenceTier.Enhanced, true)]
    [InlineData(1, 0, MonthlyVolume.Under1000, SourceOfFunds.Pension, false, DueDiligenceTier.Enhanced, true)]
    [InlineData(1, 1, MonthlyVolume.Under1000, SourceOfFunds.Pension, false, DueDiligenceTier.Enhanced, true)]
    public void IsNeeded_HitsAndTier_AHitOrEnhanced(
        int strong, int weak, MonthlyVolume volume, SourceOfFunds funds, bool pep, DueDiligenceTier tier, bool expected)
    {
        var file = SyntheticCustomer.File(volume: volume, funds: funds, pep: pep);
        var run = SyntheticCustomer.Run(file, strong, weak);
        var assessment = RiskAssessment.Assess(Guid.NewGuid(), file, run, _now);
        Assert.Equal(tier, assessment.Tier);

        Assert.Equal(expected, ReviewCase.IsNeeded(run, assessment));

        if (!expected)
        {
            Assert.Throws<InvalidOperationException>(() => ReviewCase.Open(Guid.NewGuid(), run, assessment, _now));
        }
    }

    [Fact]
    public void Lifecycle_OpenStartFinish_RecordsWhoAndWhen()
    {
        var work = new Work(strong: 1, weak: 0);
        Assert.Equal((ReviewCaseStatus.Open, 1, _now), (work.Case.Status, work.Case.Version, work.Case.OpenedAt));
        Assert.Equal((work.Assessment.Id, work.Assessment.CustomerFileId), (work.Case.RiskAssessmentId, work.Case.CustomerFileId));
        Assert.False(work.Case.HasWorked(_analyst.UserId));

        Assert.Null(work.Case.Start(1, _analyst, _now.AddTicks(17)));

        Assert.Equal((ReviewCaseStatus.InProgress, 2, _analyst.UserId, _now.AddTicks(10)),
            (work.Case.Status, work.Case.Version, work.Case.StartedBy, work.Case.StartedAt));
        Assert.True(work.Case.HasWorked(_analyst.UserId));
        Assert.False(work.Case.HasWorked(_reviewer.UserId));

        // Somebody else finishes it.
        Assert.Null(work.Finish(2, _reviewer, Unclear("STRONG-1")));

        Assert.Equal((ReviewCaseStatus.Escalated, 3, _reviewer.UserId, _now, ReviewOutcome.Escalated),
            (work.Case.Status, work.Case.Version, work.Case.FinishedBy, work.Case.FinishedAt, work.Case.Outcome));
        Assert.True(work.Case.HasWorked(_analyst.UserId));
        Assert.True(work.Case.HasWorked(_reviewer.UserId));
        Assert.False(work.Case.HasWorked(Guid.NewGuid()));
    }

    [Theory]
    [MemberData(nameof(AllButOpen))]
    public void Start_NotOpen_IsRefusedAndChangesNothing(ReviewCaseStatus status)
    {
        var work = new Work(strong: 1, weak: 0);
        SetStatus(work.Case, status);

        Assert.IsType<StaleVersion>(work.Case.Start(2, _analyst, _now));
        Assert.IsType<CaseNotOpen>(work.Case.Start(1, _analyst, _now));

        Assert.Equal((status, 1, null), (work.Case.Status, work.Case.Version, work.Case.StartedBy));
    }

    [Theory]
    [MemberData(nameof(AllButInProgress))]
    public void Finish_NotInProgress_IsRefusedAndChangesNothing(ReviewCaseStatus status)
    {
        var work = new Work(strong: 1, weak: 0);
        SetStatus(work.Case, status);

        Assert.IsType<StaleVersion>(work.Finish(2, _analyst, Unclear("STRONG-1")));
        Assert.IsType<CaseNotInProgress>(work.Finish(1, _analyst, Unclear("STRONG-1")));

        Assert.Equal((status, 1, null, null), (work.Case.Status, work.Case.Version, work.Case.FinishedBy, work.Case.Outcome));
        Assert.Empty(work.Case.Findings);
    }

    [Fact]
    public void Start_OpenWithAnotherVersion_IsStale() =>
        Assert.IsType<StaleVersion>(new Work(strong: 1, weak: 0).Case.Start(2, _analyst, _now));

    [Theory]
    [InlineData(false, "FalsePositive", ReviewOutcome.Dismissed)]
    [InlineData(false, "FalsePositive FalsePositive", ReviewOutcome.Dismissed)]
    [InlineData(false, "FalsePositive Unclear", ReviewOutcome.Escalated)]
    [InlineData(false, "FalsePositive ConfirmedMatch", ReviewOutcome.Escalated)]
    [InlineData(false, "Unclear", ReviewOutcome.Escalated)]
    [InlineData(false, "ConfirmedMatch", ReviewOutcome.Escalated)]
    [InlineData(true, "", ReviewOutcome.Escalated)]
    [InlineData(true, "FalsePositive", ReviewOutcome.Escalated)]
    [InlineData(true, "FalsePositive FalsePositive", ReviewOutcome.Escalated)]
    [InlineData(true, "Unclear", ReviewOutcome.Escalated)]
    [InlineData(true, "ConfirmedMatch", ReviewOutcome.Escalated)]
    public void Finish_FindingsByTier_DeriveTheOutcome(bool isEnhanced, string findings, ReviewOutcome expected)
    {
        var each = findings.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<HitFinding>).ToArray();
        // Weak hits alone are Standard, and a declared PEP is Enhanced.
        var work = new Work(strong: 0, weak: each.Length, pep: isEnhanced);
        Assert.Equal(isEnhanced ? DueDiligenceTier.Enhanced : DueDiligenceTier.Standard, work.Assessment.Tier);
        Assert.Null(work.Case.Start(1, _analyst, _now));

        Assert.Null(work.Finish(2, _analyst, [.. each.Select((finding, index) => new ReviewCaseFinding
        {
            Reference = $"WEAK-{index + 1}",
            Finding = finding,
            Reason = finding == HitFinding.FalsePositive ? FalsePositiveReason.DifferentDateOfBirth : null,
        })]));

        Assert.Equal(expected, work.Case.Outcome);
        Assert.Equal(expected.ToString(), work.Case.Status.ToString());
    }

    [Theory]
    [InlineData("STRONG-1", "findings required")]
    [InlineData("", "findings required")]
    [InlineData("STRONG-1 WEAK-1 WEAK-1", "findings[2].reference invalid")]
    [InlineData("STRONG-1 STRONG-1", "findings[1].reference invalid,findings required")]
    [InlineData("STRONG-1 WEAK-1 NONE-1", "findings[2].reference invalid")]
    [InlineData("strong-1 WEAK-1", "findings[0].reference invalid,findings required")]
    public void Finish_ReferencesDoNotCoverTheHitsOnce_AreRefused(string references, string expected)
    {
        var work = new Work(strong: 1, weak: 1);
        Assert.Null(work.Case.Start(1, _analyst, _now));

        var failure = work.Finish(
            2, _analyst, [.. references.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Unclear)]);

        Assert.Equal(expected, Errors(failure));
        Assert.Equal((ReviewCaseStatus.InProgress, 2, null), (work.Case.Status, work.Case.Version, work.Case.Outcome));
        Assert.Empty(work.Case.Findings);
    }

    [Theory]
    // The customer was born on 1990-02-03 and is from PE.
    [InlineData("1980-01-01", "CL", FalsePositiveReason.DifferentDateOfBirth, null)]
    [InlineData("1980-01-01", "CL", FalsePositiveReason.DifferentNationality, null)]
    [InlineData("1990-02-03", "CL", FalsePositiveReason.DifferentDateOfBirth, FieldCodes.SameValue)]
    [InlineData("1990-02-03", "CL", FalsePositiveReason.DifferentNationality, null)]
    [InlineData("1980-01-01", "CL PE", FalsePositiveReason.DifferentNationality, FieldCodes.SameValue)]
    [InlineData("1980-01-01", "CL PE", FalsePositiveReason.DifferentDateOfBirth, null)]
    [InlineData(null, "CL", FalsePositiveReason.DifferentDateOfBirth, FieldCodes.NotOnTheList)]
    [InlineData("1980-01-01", "", FalsePositiveReason.DifferentNationality, FieldCodes.NotOnTheList)]
    [InlineData("1980-01-01", "CL", null, FieldCodes.Required)]
    public void Finish_ReasonAgainstTheEntry_MustBeTrue(
        string? dateOfBirth, string nationalities, FalsePositiveReason? reason, string? expected)
    {
        var list = ScreeningListVersion.Publish(
            Guid.NewGuid(), 1, "test", new DateOnly(2026, 12, 1),
            [ScreeningEntry.Create("ONE-1", "Pep", "Zorvan Quillmar", [], dateOfBirth, nationalities.Split(' ', StringSplitOptions.RemoveEmptyEntries))],
            _now);
        var work = new Work(list, pep: false);
        Assert.Null(work.Case.Start(1, _analyst, _now));

        var failure = work.Finish(
            2, _analyst, new ReviewCaseFinding { Reference = "ONE-1", Finding = HitFinding.FalsePositive, Reason = reason });

        Assert.Equal(expected is null ? null : $"findings[0].reason {expected}", Errors(failure));
    }

    [Theory]
    // The customer is Zorvan Quillmar.
    [InlineData("Zorvan Quillmar", true)]
    [InlineData("Quillmar Zorvan", true)]
    [InlineData("ZÓRVAN QUÍLLMAR", true)]
    // The score is 1 here too, and the names do differ.
    [InlineData("Zorvan Quillmar Besomiro", false)]
    [InlineData("Zorvan Quilmar", false)]
    public void Finish_DifferentNameAsTheReason_IsRefusedOnlyWhenTheWholeNamesAreEqual(string name, bool isSame)
    {
        var list = ScreeningListVersion.Publish(
            Guid.NewGuid(), 1, "test", new DateOnly(2026, 12, 1),
            [ScreeningEntry.Create("ONE-1", "Pep", "Hadrik Lunde", [name], null, [])], _now);
        var work = new Work(list, pep: false);
        var hit = Assert.Single(work.Run.Hits);
        Assert.Equal(isSame, hit.SameName);
        Assert.Equal(name != "Zorvan Quilmar", new NameScore(hit.SortedText, hit.TokenAlignment).Value == 1);
        Assert.Null(work.Case.Start(1, _analyst, _now));

        var failure = work.Finish(2, _analyst, new ReviewCaseFinding
        {
            Reference = "ONE-1",
            Finding = HitFinding.FalsePositive,
            Reason = FalsePositiveReason.DifferentName,
        });

        Assert.Equal(isSame ? "findings[0].reason same_value" : null, Errors(failure));
    }

    [Theory]
    [InlineData(HitFinding.ConfirmedMatch)]
    [InlineData(HitFinding.Unclear)]
    public void Finish_ReasonWithoutAFalsePositive_IsRefused(HitFinding finding)
    {
        var work = new Work(strong: 0, weak: 1);
        Assert.Null(work.Case.Start(1, _analyst, _now));

        Assert.Equal("findings[0].reason invalid", Errors(work.Finish(2, _analyst, new ReviewCaseFinding
        {
            Reference = "WEAK-1",
            Finding = finding,
            Reason = FalsePositiveReason.DifferentName,
        })));
    }

    [Fact]
    public void Finish_AssessmentOrListOfAnother_Throws()
    {
        var work = new Work(strong: 0, weak: 1);
        var other = new Work(strong: 0, weak: 1);
        Assert.Null(work.Case.Start(1, _analyst, _now));

        Assert.Throws<InvalidOperationException>(
            () => work.Case.Finish(2, [Unclear("WEAK-1")], other.Run, other.Assessment, work.List, _analyst, _now));
        var list = ScreeningListVersion.Publish(
            Guid.NewGuid(), 8, "other", new DateOnly(2026, 12, 1), work.List.Entries, _now);
        Assert.Throws<InvalidOperationException>(
            () => work.Case.Finish(2, [Unclear("WEAK-1")], work.Run, work.Assessment, list, _analyst, _now));
    }

    private static ReviewCaseFinding Unclear(string reference) =>
        new() { Reference = reference, Finding = HitFinding.Unclear, Reason = null };

    private static string? Errors(Failure? failure) => failure is null
        ? null
        : string.Join(',', Assert.IsType<InvalidFields>(failure).Errors.Select(error => $"{error.Field} {error.Code}"));

    private static void SetStatus(ReviewCase reviewCase, ReviewCaseStatus status) =>
        typeof(ReviewCase).GetProperty(nameof(ReviewCase.Status))!.SetValue(reviewCase, status);

    /// <summary>A case with all that it is finished with.</summary>
    private sealed class Work
    {
        public Work(int strong, int weak, bool pep = false)
            : this(SyntheticCustomer.List(strong, weak), pep || strong + weak == 0)
        {
        }

        public Work(ScreeningListVersion list, bool pep)
        {
            var file = SyntheticCustomer.File(pep: pep);
            List = list;
            Run = ScreeningRun.Screen(Guid.NewGuid(), file, list, _now);
            Assessment = RiskAssessment.Assess(Guid.NewGuid(), file, Run, _now);
            Case = ReviewCase.Open(Guid.NewGuid(), Run, Assessment, _now);
        }

        public ScreeningListVersion List { get; }

        public ScreeningRun Run { get; }

        public RiskAssessment Assessment { get; }

        public ReviewCase Case { get; }

        public Failure? Finish(int version, Actor actor, params ReviewCaseFinding[] findings) =>
            Case.Finish(version, findings, Run, Assessment, List, actor, _now);
    }
}
