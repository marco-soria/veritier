using System.Reflection;
using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Reviews;
using VeriTier.Domain.RiskScoring;
using VeriTier.UnitTests.Decisions;

namespace VeriTier.UnitTests.Reviews;

public sealed class ReviewRuleTests
{
    // Computed outside .NET. If either changes, evidence that is already stored stops matching: add a format version.
    private const string GoldenHash = "8635ca2bef15c3425f3eacbcd671aa123367dc7d965b7de324f15787fd29f636";

    private const string GoldenText = """
        veritier-review-evidence-v1
        36:00000000-0000-4000-8000-0000000000e1
        36:00000000-0000-4000-8000-0000000000f1
        36:00000000-0000-4000-8000-0000000000d1
        14:RequestedEarly
        10:2029-12-23
        36:00000000-0000-4000-8000-0000000000a6
        27:2026-12-23T10:00:00.000000Z

        """;

    private static readonly DateOnly _dueOn = new(2029, 12, 23);

    public static TheoryData<string> Fields => [.. typeof(FileReview).GetProperties().Select(property => property.Name)];

    public static TheoryData<CustomerFileStatus> OtherStates =>
        [.. Enum.GetValues<CustomerFileStatus>().Where(status => status != CustomerFileStatus.Approved)];

    /// <summary>The day begins at midnight in UTC, whatever the offset of the clock.</summary>
    [Theory]
    [InlineData("2026-12-23T10:00:00Z", "CircumstancesChanged,RequestedEarly")]
    [InlineData("2029-12-22T23:59:59Z", "CircumstancesChanged,RequestedEarly")]
    [InlineData("2029-12-23T04:59:59+05:00", "CircumstancesChanged,RequestedEarly")]
    [InlineData("2029-12-23T00:00:00Z", "Due")]
    [InlineData("2029-12-22T19:00:00-05:00", "Due")]
    [InlineData("2029-12-24T00:00:00Z", "Due")]
    [InlineData("2039-01-01T00:00:00Z", "Due")]
    public void Evaluate_ApprovedFile_GivesTheReasonsOfTheDay(string now, string expected)
    {
        foreach (var actor in new[] { DecisionScene.Analyst, DecisionScene.Reviewer, DecisionScene.User(1, Role.Admin, Role.Analyst) })
        {
            var option = Evaluate(actor: actor, now: Time(now));

            Assert.Null(option.Refusal);
            Assert.Equal(expected, string.Join(',', option.Reasons));
        }
    }

    /// <summary>New hits are the only reason, on the day before, the day and the day after the date (ADR-0021).</summary>
    [Theory]
    [InlineData(-1, 0, "CircumstancesChanged,RequestedEarly")]
    [InlineData(0, 0, "Due")]
    [InlineData(1, 0, "Due")]
    [InlineData(-1, 1, "NewScreeningList")]
    [InlineData(0, 1, "NewScreeningList")]
    [InlineData(1, 2, "NewScreeningList")]
    public void EvaluateAndStart_WithAndWithoutNewHits_GiveAndAcceptOnlyTheirReasons(int days, int newHits, string expected)
    {
        var now = DecisionScene.Now.AddYears(3).AddDays(days);

        Assert.Equal(expected, string.Join(',', Evaluate(now: now, newHits: newHits).Reasons));

        foreach (var reason in Enum.GetValues<ReviewReason>())
        {
            var started = Start(Approved().File, reason, now, newHits);
            Assert.Equal(expected.Split(',').Contains(reason.ToString()), started.Failure is null);
            // The review keeps the date, whatever its reason.
            Assert.True(started.Failure is InvalidFields || started.Value.DueOn == _dueOn);
        }
    }

    [Fact]
    public void Evaluate_NewHitsOfAFileThatIsNotApproved_AreNoReason() =>
        Assert.IsType<NotApproved>(Evaluate(CustomerFileStatus.InReview, newHits: 1).Refusal);

    [Theory]
    [MemberData(nameof(OtherStates))]
    public void Evaluate_AnotherState_IsRefused(CustomerFileStatus status)
    {
        var option = Evaluate(status);

        Assert.IsType<NotApproved>(option.Refusal);
        Assert.Empty(option.Reasons);
    }

    [Fact]
    public void Evaluate_SeveralRefusals_TheFirstOneIsTheAnswer()
    {
        var guest = DecisionScene.User(1);

        Assert.IsType<StaleVersion>(Evaluate(CustomerFileStatus.Draft, seen: 1, actor: guest).Refusal);
        Assert.IsType<NotApproved>(Evaluate(CustomerFileStatus.Draft, actor: guest).Refusal);
        Assert.IsType<ReadOnlyUser>(Evaluate(actor: guest).Refusal);
        Assert.IsType<ReadOnlyUser>(Evaluate(actor: DecisionScene.User(1, Role.Admin)).Refusal);
    }

    [Theory]
    [InlineData(ReviewReason.Due, -1, false)]
    [InlineData(ReviewReason.Due, 0, true)]
    [InlineData(ReviewReason.Due, 1, true)]
    [InlineData(ReviewReason.CircumstancesChanged, -1, true)]
    [InlineData(ReviewReason.CircumstancesChanged, 0, false)]
    [InlineData(ReviewReason.RequestedEarly, -1, true)]
    [InlineData(ReviewReason.RequestedEarly, 0, false)]
    [InlineData(ReviewReason.NewScreeningList, -1, false)]
    [InlineData(ReviewReason.NewScreeningList, 0, false)]
    public void Start_EachReasonAroundTheDate_StartsOrChangesNothing(ReviewReason reason, int days, bool isPossible)
    {
        var file = Approved().File;
        var before = (file.Status, file.Version, file.UpdatedAt, file.Preparers.Count);
        var now = DecisionScene.Now.AddYears(3).AddDays(days);

        var result = Start(file, reason, now: now);

        if (isPossible)
        {
            Assert.Equal((reason, _dueOn, now), (result.Value.Reason, result.Value.DueOn, result.Value.StartedAt));
            Assert.Equal((CustomerFileStatus.InReview, before.Version + 1, now), (file.Status, file.Version, file.UpdatedAt));
        }
        else
        {
            var error = Assert.Single(Assert.IsType<InvalidFields>(result.Failure).Errors);
            Assert.Equal(("reason", "invalid"), (error.Field, error.Code));
            Assert.Equal(before, (file.Status, file.Version, file.UpdatedAt, file.Preparers.Count));
        }
    }

    [Fact]
    public void Start_ApprovedFile_CanBeEditedAndSubmittedAndKeepsTheDateUntilTheDecision()
    {
        var scene = Approved();
        var file = scene.File;
        var (tier, points) = (file.Tier, file.Points);

        Assert.Null(Start(file).Failure);

        Assert.True(file.IsEditable);
        Assert.Equal((tier, points, _dueOn), (file.Tier, file.Points, file.NextReviewOn));
        Assert.IsType<NotApproved>(Start(file).Failure);
        scene.Submit();
        Assert.Equal((CustomerFileStatus.Submitted, _dueOn), (file.Status, file.NextReviewOn));
        Assert.Equal("PreparedByYou PreparedByYou PreparedByYou", scene.Answers(DecisionScene.Analyst));
        scene.Decide(DecisionKind.RequestInformation, DecisionReason.Identity);
        Assert.Null(file.NextReviewOn);
    }

    [Theory]
    [InlineData(DueDiligenceTier.Enhanced, false, true)]
    [InlineData(DueDiligenceTier.Standard, true, true)]
    [InlineData(DueDiligenceTier.Standard, false, false)]
    [InlineData(DueDiligenceTier.Simplified, false, false)]
    public void LeavesItToAnotherReviewer_OnlyForAReviewer(DueDiligenceTier tier, bool pep, bool expected)
    {
        Assert.Equal(expected, ReviewRule.LeavesItToAnotherReviewer(tier, pep, DecisionScene.Reviewer));
        Assert.False(ReviewRule.LeavesItToAnotherReviewer(tier, pep, DecisionScene.Analyst));
    }

    [Fact]
    public void Evidence_Known_MatchesTheGoldenVector()
    {
        var review = Known();

        Assert.Equal(GoldenText.ReplaceLineEndings("\n"), ReviewEvidence.ToCanonicalForm(review));
        Assert.Equal(GoldenHash, Convert.ToHexStringLower(ReviewEvidence.ComputeHash(review)));
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public void ComputeHash_AnyFieldChanged_IsAnother(string field)
    {
        var review = Known();
        var before = ReviewEvidence.ComputeHash(review);

        Set(review, field, typeof(FileReview).GetProperty(field)!.GetValue(review) switch
        {
            Guid => new Guid("00000000-0000-4000-8000-0000000000ff"),
            ReviewReason => ReviewReason.Due,
            DateTimeOffset time => time.AddMicroseconds(1),
            DateOnly date => date.AddDays(1),
            var value => throw new InvalidOperationException($"No other value for {value?.GetType()}."),
        });

        Assert.NotEqual(before, ReviewEvidence.ComputeHash(review));
    }

    private static DecisionScene Approved()
    {
        var scene = new DecisionScene().Submit();
        Assert.Null(scene.Decide(DecisionKind.Approve).Failure);
        Assert.Equal(_dueOn, scene.File.NextReviewOn);
        return scene;
    }

    private static Result<FileReview> Start(CustomerFile file, ReviewReason reason = ReviewReason.RequestedEarly, DateTimeOffset? now = null, int newHits = 0) =>
        FileReview.Start(
            new Guid("00000000-0000-4000-8000-0000000000e1"), file, new Guid("00000000-0000-4000-8000-0000000000d1"),
            newHits, file.Version, reason, DecisionScene.Analyst, now ?? DecisionScene.Now);

    private static FileReview Known() => Start(Approved().File).Value;

    private static ReviewOption Evaluate(
        CustomerFileStatus status = CustomerFileStatus.Approved, int seen = 3, Actor? actor = null, DateTimeOffset? now = null,
        int newHits = 0) =>
        ReviewRule.Evaluate(status, 3, _dueOn, newHits, seen, actor ?? DecisionScene.Analyst, now ?? DecisionScene.Now);

    private static DateTimeOffset Time(string text) => DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    private static void Set(FileReview review, string field, object value) =>
        typeof(FileReview).GetProperty(field, BindingFlags.Public | BindingFlags.Instance)!.SetValue(review, value);
}
