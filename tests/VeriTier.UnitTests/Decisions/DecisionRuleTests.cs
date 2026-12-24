using VeriTier.Domain;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.RiskScoring;
using static VeriTier.UnitTests.Decisions.DecisionScene;

namespace VeriTier.UnitTests.Decisions;

public sealed class DecisionRuleTests
{
    private const string AllOk = "ok ok ok";
    private const HitFinding Other = HitFinding.FalsePositive;
    private const HitFinding Same = HitFinding.ConfirmedMatch;
    private const HitFinding Unclear = HitFinding.Unclear;

    private static readonly Actor _admin = User(0xa8, Role.Admin);
    private static readonly Actor _guest = User(0xa9);

    private static string All(string refusal) => $"{refusal} {refusal} {refusal}";

    [Theory]
    [InlineData("", "ReadOnlyUser", "ReadOnlyUser")]
    [InlineData("Admin", "ReadOnlyUser", "ReadOnlyUser")]
    [InlineData("Analyst", "ok", "NeedsReviewer")]
    [InlineData("Reviewer", "ok", "ok")]
    [InlineData("Analyst,Reviewer", "ok", "ok")]
    [InlineData("Admin,Analyst", "ok", "NeedsReviewer")]
    [InlineData("Admin,Reviewer", "ok", "ok")]
    public void Evaluate_EachRole_DependsOnTheTierAndTheCase(string roles, string open, string reserved)
    {
        var user = User(0xb1, [.. roles.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<Role>)]);

        // Simplified and Standard without a case, and Standard with a dismissed one.
        Assert.Equal(All(open), new DecisionScene().Submit().Answers(user));
        var standard = new DecisionScene(volume: MonthlyVolume.From20000, funds: SourceOfFunds.PropertySale).Submit();
        Assert.Equal(DueDiligenceTier.Standard, standard.File.Tier);
        Assert.Equal(All(open), standard.Answers(user));
        Assert.Equal(All(open), new DecisionScene().Submit(weak: 1, starter: Starter).Finish(Other).Answers(user));

        // Enhanced, and Standard with an escalated case.
        Assert.Equal(All(reserved), new DecisionScene(pep: true).Submit(starter: Starter).Finish().Answers(user));
        Assert.Equal(All(reserved), new DecisionScene().Submit(weak: 1, starter: Starter).Finish(Unclear).Answers(user));
    }

    [Fact]
    public void Evaluate_StateOfTheFile_OnlySubmitted()
    {
        var scene = new DecisionScene();
        Assert.Equal(All("NotSubmitted"), scene.Answers(Reviewer));
        scene.Submit();
        Assert.Equal(AllOk, scene.Answers(Reviewer));

        foreach (var kind in Enum.GetValues<DecisionKind>())
        {
            var decided = new DecisionScene().Submit();
            Assert.Null(decided.Decide(kind, decided.Option(kind, Reviewer).Reasons.Cast<DecisionReason?>().FirstOrDefault()).Failure);
            Assert.Equal(All("NotSubmitted"), decided.Answers(User(0xb1, Role.Reviewer)));
        }
    }

    [Fact]
    public void Evaluate_StateOfTheCase_MustBeFinished()
    {
        Assert.Equal(All("CaseNotFinished"), new DecisionScene().Submit(weak: 1, opensCase: false).Answers(Reviewer));
        Assert.Equal(All("CaseNotFinished"), new DecisionScene(pep: true).Submit(opensCase: false).Answers(Reviewer));
        Assert.Equal(All("CaseNotFinished"), new DecisionScene().Submit(weak: 1).Answers(Reviewer));
        var started = new DecisionScene().Submit(weak: 1, starter: Starter);
        Assert.Equal(All("CaseNotFinished"), started.Answers(Reviewer));
        Assert.Equal(AllOk, started.Finish(Other).Answers(Reviewer));
    }

    [Fact]
    public void Evaluate_PreparersAndWorkers_AreRefusedWhateverTheirRole()
    {
        var scene = new DecisionScene().Submit(weak: 1, starter: Starter).Finish(Other);

        Assert.All([Creator, Submitter], user => Assert.Equal(All("PreparedByYou"), scene.Answers(user)));
        Assert.All([Starter, Finisher], user => Assert.Equal(All("WorkedByYou"), scene.Answers(user)));
        Assert.All([Creator, Starter], user => Assert.EndsWith(
            "ByYou", scene.Answers(new Actor(user.UserId, Enum.GetValues<Role>())), StringComparison.Ordinal));
        Assert.Equal(AllOk, scene.Answers(Analyst));
    }

    [Fact]
    public void Evaluate_WorkerOfAnEarlierCase_IsStillRefused()
    {
        var scene = new DecisionScene().Submit(weak: 1, starter: Starter).Finish(Other);
        Assert.Null(scene.Decide(DecisionKind.RequestInformation, DecisionReason.Identity).Failure);
        scene.Submit(weak: 1, starter: Creator).Finish(Other);

        Assert.Equal(All("WorkedByYou"), scene.Answers(Starter));
        Assert.Equal(AllOk, scene.Answers(Analyst));
        // Deciding on it before is no work on a case.
        Assert.Equal(AllOk, scene.Answers(Reviewer));
    }

    [Theory]
    [InlineData(1, 0, "ConfirmedMatch", "SanctionsMatch ok SanctionsMatch", false, 0)]
    [InlineData(1, 1, "ConfirmedMatch ConfirmedMatch", "SanctionsMatch ok SanctionsMatch", false, 0)]
    [InlineData(1, 1, "ConfirmedMatch Unclear", "SanctionsMatch ok SanctionsMatch", false, 0)]
    [InlineData(1, 0, "Unclear", AllOk, true, 12)]
    [InlineData(0, 1, "FalsePositive", AllOk, false, 24)]
    [InlineData(0, 1, "Unclear", AllOk, true, 24)]
    [InlineData(0, 1, "ConfirmedMatch", AllOk, false, 12)]
    [InlineData(0, 2, "ConfirmedMatch Unclear", AllOk, true, 12)]
    [InlineData(0, 2, "FalsePositive Unclear", AllOk, true, 24)]
    [InlineData(0, 0, "", AllOk, false, 36)]
    public void Evaluate_KindsOfFinding_DecideWhatIsPossible(
        int strong, int weak, string findings, string expected, bool needsStatement, int months)
    {
        var scene = new DecisionScene().Submit(strong, weak, starter: Starter);
        if (strong + weak > 0)
        {
            scene.Finish([.. findings.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<HitFinding>)]);
        }

        Assert.Equal(expected, scene.Answers(Reviewer));
        var approval = scene.Option(DecisionKind.Approve, Reviewer);
        Assert.Equal(needsStatement, approval.NeedsStatement);
        Assert.Equal(months == 0 ? null : new DateOnly(2026, 12, 23).AddMonths(months), approval.NextReviewOn);
        Assert.Equal(
            expected == AllOk ? "RiskTooHigh InformationNotReliable" : "ConfirmedSanctionsMatch",
            string.Join(' ', scene.Option(DecisionKind.Reject, Reviewer).Reasons));
    }

    /// <summary>Every check fails at first. Repairing them one by one shows each refusal, in the order of ADR-0017.</summary>
    [Fact]
    public void Evaluate_SeveralChecksFail_TheFirstIsTheAnswer()
    {
        var file = new DecisionScene();
        Assert.Equal(All("StaleVersion"), file.Answers(_guest, version: 9));
        Assert.Equal(All("NotSubmitted"), file.Answers(_guest));

        var scene = file.Submit(strong: 1, starter: Creator);
        Assert.Equal(All("CaseNotFinished"), scene.Answers(_guest));
        Assert.Equal(All("CaseNotFinished"), scene.Answers(Creator));

        scene.Finish(Same);
        Assert.Equal(All("StaleVersion"), scene.Answers(_guest, version: 1));
        // The creator, now without a role, prepared the file and worked on its case.
        Assert.Equal(All("ReadOnlyUser"), scene.Answers(new Actor(Creator.UserId, [])));
        Assert.Equal(All("ReadOnlyUser"), scene.Answers(_admin));
        Assert.Equal(All("PreparedByYou"), scene.Answers(Creator));
        Assert.Equal(All("WorkedByYou"), scene.Answers(new Actor(Finisher.UserId, [Role.Analyst])));
        Assert.Equal(All("NeedsReviewer"), scene.Answers(Analyst));
        Assert.Equal("SanctionsMatch ok SanctionsMatch", scene.Answers(Reviewer));
    }

    [Theory]
    [InlineData("2026-12-23T10:00:00Z", 36, "2029-12-23")]
    [InlineData("2028-02-29T10:00:00Z", 36, "2031-02-28")]
    [InlineData("2028-02-29T10:00:00Z", 24, "2030-02-28")]
    [InlineData("2028-02-29T10:00:00Z", 12, "2029-02-28")]
    [InlineData("2025-02-28T10:00:00Z", 36, "2028-02-28")]
    [InlineData("2026-08-31T10:00:00Z", 24, "2028-08-31")]
    // The date in UTC, whatever the offset.
    [InlineData("2026-12-31T23:59:59Z", 12, "2027-12-31")]
    [InlineData("2027-01-01T01:00:00+02:00", 12, "2027-12-31")]
    [InlineData("2026-12-31T22:00:00-05:00", 12, "2028-01-01")]
    public void Decide_Approval_SetsTheNextReview(string now, int months, string expected)
    {
        var scene = months switch
        {
            36 => new DecisionScene().Submit(),
            24 => new DecisionScene().Submit(weak: 1, starter: Starter).Finish(Other),
            _ => new DecisionScene(pep: true).Submit(starter: Starter).Finish(),
        };

        var decision = scene.Decide(
            DecisionKind.Approve, now: DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture)).Value;

        Assert.Equal(DateOnly.ParseExact(expected, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), decision.NextReviewOn);
        Assert.Equal(decision.NextReviewOn, scene.File.NextReviewOn);
    }

    [Theory]
    [InlineData(DecisionKind.Approve, "", false, "")]
    [InlineData(DecisionKind.Approve, "RiskTooHigh", false, "reason invalid")]
    [InlineData(DecisionKind.Approve, "", true, "statement invalid")]
    [InlineData(DecisionKind.Reject, "RiskTooHigh", false, "")]
    [InlineData(DecisionKind.Reject, "InformationNotReliable", false, "")]
    [InlineData(DecisionKind.Reject, "", false, "reason required")]
    [InlineData(DecisionKind.Reject, "ConfirmedSanctionsMatch", false, "reason invalid")]
    [InlineData(DecisionKind.Reject, "Identity", true, "reason invalid,statement invalid")]
    [InlineData(DecisionKind.RequestInformation, "Identity", false, "")]
    [InlineData(DecisionKind.RequestInformation, "Document", false, "")]
    [InlineData(DecisionKind.RequestInformation, "Residence", false, "")]
    [InlineData(DecisionKind.RequestInformation, "OccupationAndFunds", false, "")]
    [InlineData(DecisionKind.RequestInformation, "", false, "reason required")]
    [InlineData(DecisionKind.RequestInformation, "RiskTooHigh", false, "reason invalid")]
    public void Decide_ReasonByKind_MustBelongToIt(DecisionKind kind, string reason, bool statement, string expected) =>
        AssertErrors(expected, new DecisionScene().Submit(), kind, reason, statement);

    [Theory]
    [InlineData(false, DecisionKind.Approve, "", false, "statement required")]
    [InlineData(false, DecisionKind.Approve, "", true, "")]
    [InlineData(false, DecisionKind.Reject, "RiskTooHigh", true, "statement invalid")]
    [InlineData(false, DecisionKind.RequestInformation, "Identity", false, "")]
    [InlineData(true, DecisionKind.Reject, "ConfirmedSanctionsMatch", false, "")]
    [InlineData(true, DecisionKind.Reject, "RiskTooHigh", false, "reason invalid")]
    [InlineData(true, DecisionKind.Reject, "", false, "reason required")]
    public void Decide_UnclearOrSanctions_ChangesWhatIsNeeded(
        bool isSanctions, DecisionKind kind, string reason, bool statement, string expected) => AssertErrors(
            expected,
            isSanctions
                ? new DecisionScene().Submit(strong: 1, starter: Starter).Finish(Same)
                : new DecisionScene().Submit(weak: 1, starter: Starter).Finish(Unclear),
            kind, reason, statement);

    [Theory]
    [InlineData(DecisionKind.Approve, null, CustomerFileStatus.Approved)]
    [InlineData(DecisionKind.Reject, DecisionReason.RiskTooHigh, CustomerFileStatus.Rejected)]
    [InlineData(DecisionKind.RequestInformation, DecisionReason.Document, CustomerFileStatus.InformationRequested)]
    public void Decide_EachKind_MovesTheFileAndRecordsWho(DecisionKind kind, DecisionReason? reason, CustomerFileStatus status)
    {
        var scene = new DecisionScene().Submit();
        var (tier, points) = (scene.File.Tier, scene.File.Points);

        var decision = scene.Decide(kind, reason, now: Now.AddTicks(17)).Value;

        Assert.Equal((scene.File.Id, scene.Basis.Assessment!.Id, kind, reason, false, Reviewer.UserId, Now.AddTicks(10)), (
            decision.CustomerFileId, decision.RiskAssessmentId, decision.Kind, decision.Reason, decision.Statement,
            decision.DecidedBy, decision.DecidedAt));
        Assert.Equal((status, 3, tier, points), (scene.File.Status, scene.File.Version, scene.File.Tier, scene.File.Points));
        Assert.Equal(kind == DecisionKind.Approve, scene.File.NextReviewOn is not null);
        Assert.Equal(status == CustomerFileStatus.InformationRequested, scene.File.IsEditable);
        // A decider is no preparer.
        Assert.DoesNotContain(scene.File.Preparers, preparer => preparer.UserId == Reviewer.UserId);
    }

    [Fact]
    public void EditAndSubmit_InformationRequested_KeepTheStateAndThenSubmitAgain()
    {
        var scene = new DecisionScene().Submit();
        Assert.Null(scene.Decide(DecisionKind.RequestInformation, DecisionReason.Identity).Failure);
        var file = scene.File;

        file.Edit(file.Person, file.Document, file.Risk, Analyst, Now);
        Assert.Equal((CustomerFileStatus.InformationRequested, 4), (file.Status, file.Version));
        Assert.Equal(All("NotSubmitted"), scene.Answers(Reviewer));

        scene.Submit();
        Assert.Equal((CustomerFileStatus.Submitted, 5), (file.Status, file.Version));
        // Whoever corrected it is a preparer now.
        Assert.Equal(All("PreparedByYou"), scene.Answers(Analyst));
        Assert.Equal(AllOk, scene.Answers(Reviewer));
    }

    [Theory]
    [InlineData(DecisionKind.Approve, null)]
    [InlineData(DecisionKind.Reject, DecisionReason.RiskTooHigh)]
    public void EditAndSubmit_Decided_Throw(DecisionKind kind, DecisionReason? reason)
    {
        var scene = new DecisionScene().Submit();
        Assert.Null(scene.Decide(kind, reason).Failure);

        Assert.Throws<InvalidOperationException>(
            () => scene.File.Edit(scene.File.Person, scene.File.Document, scene.File.Risk, Analyst, Now));
        Assert.Throws<InvalidOperationException>(() => scene.Submit());
    }

    [Fact]
    public void Basis_PartsOfAnotherFile_Throws()
    {
        var one = new DecisionScene().Submit(weak: 1).Basis;
        var other = new DecisionScene().Submit(weak: 1).Basis;

        // The same file id with the parts of another submission.
        Assert.Throws<InvalidOperationException>(() => new DecisionBasis(one.File, (one.Run!, other.Assessment!, one.List!), []));
        Assert.Throws<InvalidOperationException>(
            () => new DecisionBasis(SyntheticCustomer.File(id: "00000000-0000-4000-8000-0000000000f2"), null, one.Cases));
    }

    private static void AssertErrors(string expected, DecisionScene scene, DecisionKind kind, string reason, bool statement)
    {
        var version = scene.File.Version;

        var result = scene.Decide(kind, reason.Length == 0 ? null : Enum.Parse<DecisionReason>(reason), statement);

        Assert.Equal(expected, result.Failure is null
            ? string.Empty
            : string.Join(',', Assert.IsType<InvalidFields>(result.Failure).Errors.Select(error => $"{error.Field} {error.Code}")));
        Assert.Equal(result.Failure is null ? version + 1 : version, scene.File.Version);
    }
}
