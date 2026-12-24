using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;
using VeriTier.UnitTests.Decisions;

namespace VeriTier.UnitTests;

/// <summary>
/// The steps of ADR-0018 over one approved file with a case: entries 1 to 6. The integration tests tamper with a database
/// in the same way; here each step is alone with its rows.
/// </summary>
public sealed class AuditCheckTests
{
    private static readonly Guid _other = new("00000000-0000-4000-8000-0000000000ff");

    private readonly List<StoredAuditEntry> _entries = [];
    private readonly List<UnreadableRow> _unreadable = [];
    private readonly DecisionScene _scene = new DecisionScene().Submit(weak: 1, starter: DecisionScene.Starter).Finish(HitFinding.Unclear);
    private readonly CustomerFileDecision _decision;
    private List<ScreeningRun> _runs;
    private List<RiskAssessment> _assessments;
    private List<ReviewCase> _cases;
    private List<CustomerFileDecision> _decisions;
    private List<AuditedFile> _files;
    private HashSet<Guid> _lists;

    public AuditCheckTests()
    {
        var basis = _scene.Basis;
        _decision = _scene.Decide(DecisionKind.Approve, statement: true).Value;
        var (run, assessment, reviewCase, file) = (basis.Run!, basis.Assessment!, _scene.Case, _scene.File);
        Append(DecisionScene.Creator, AuditAction.CustomerFileCreated, file.Id, null, "Draft");
        Append(DecisionScene.Submitter, AuditAction.CustomerFileSubmitted, file.Id, "Draft", "Submitted", AssessmentEvidence.ComputeHash(run, assessment));
        Append(DecisionScene.Submitter, AuditAction.ReviewCaseOpened, reviewCase.Id, null, "Open");
        Append(DecisionScene.Starter, AuditAction.ReviewCaseStarted, reviewCase.Id, "Open", "InProgress");
        Append(DecisionScene.Finisher, AuditAction.ReviewCaseFinished, reviewCase.Id, "InProgress", "Escalated", ReviewCaseEvidence.ComputeHash(reviewCase));
        Append(DecisionScene.Reviewer, AuditAction.CustomerFileApproved, file.Id, "Submitted", "Approved", DecisionEvidence.ComputeHash(_decision));
        (_runs, _assessments, _cases, _decisions, _lists) = ([run], [assessment], [reviewCase], [_decision], [run.ScreeningListId]);
        _files = [FileRow()];
    }

    [Fact]
    public void Run_CorrectSet_HasNoFailureAndChecksEverything()
    {
        var result = Run();

        Assert.Empty(result.Failures);
        Assert.Equal(Enum.GetValues<AuditCheckGroup>().Except([AuditCheckGroup.Head]), result.Groups.Select(group => group.Group));
        Assert.All(result.Groups, group => Assert.Equal((0, 0), (group.Failures, group.NotChecked)));
    }

    [Fact]
    public void Run_EmptyDatabase_HasNoFailure()
    {
        _entries.Clear();
        (_runs, _assessments, _cases, _decisions, _files, _lists) = ([], [], [], [], [], []);

        Assert.Empty(Run().Failures);
        Assert.Equal("Head head_missing", Codes(Run(new AuditHead(1, default))));
    }

    [Theory]
    [InlineData("entry time", "Chain entry_changed,Cases case_opening_differs")]
    [InlineData("entry previous hash", "Chain chain_broken,Chain entry_changed")]
    [InlineData("entry removed", "Chain chain_broken")]
    [InlineData("evidence where none belongs", "Chain unexpected_evidence")]
    [InlineData("points", "Assessments assessment_changed,Assessments submission_unmatched,Assessments tier_copy_differs,FourEyes four_eyes_unproven")]
    [InlineData("tier copy", "Assessments tier_copy_differs")]
    [InlineData("list removed", "Assessments list_missing")]
    [InlineData("run removed", "Assessments run_missing")]
    [InlineData("assessment removed", "Assessments assessment_missing")]
    [InlineData("case outcome", "Cases case_changed,Cases case_outcome_differs,Cases case_end_unmatched,FourEyes four_eyes_unproven")]
    [InlineData("case status", "Cases case_state_differs")]
    [InlineData("case opening", "Cases case_opening_differs")]
    [InlineData("case starter", "Cases case_changed,Cases case_start_differs,Cases case_end_unmatched,FourEyes four_eyes_unproven")]
    [InlineData("case finisher", "Cases case_changed,Cases case_end_differs,Cases case_end_unmatched,FourEyes four_eyes_unproven")]
    [InlineData("case moved", "Cases case_moved,Cases case_changed,Cases case_end_unmatched,FourEyes four_eyes_unproven")]
    [InlineData("case removed", "Cases case_missing,Cases case_end_unmatched,Cases case_deleted,FourEyes four_eyes_unproven")]
    [InlineData("decision statement", "Decisions decision_changed,Decisions decision_unmatched")]
    [InlineData("decision removed", "Decisions decision_unmatched,FileStates file_state_differs,FileStates next_review_differs")]
    [InlineData("file status", "FileStates file_state_differs")]
    [InlineData("file review", "FileStates next_review_differs")]
    [InlineData("file removed", "FileStates file_missing")]
    [InlineData("preparer removed", "Preparers preparers_differ")]
    [InlineData("submitter", "Preparers submission_differs")]
    [InlineData("submission time", "Preparers submission_differs")]
    public void Run_OneChange_GivesItsCodes(string change, string expected)
    {
        var (assessment, reviewCase, file) = (_assessments[0], _cases[0], _files[0]);
        switch (change)
        {
            case "entry time": Change(_entries[2], nameof(StoredAuditEntry.Time), _entries[2].Time.AddSeconds(1)); break;
            case "entry previous hash": Change(_entries[2], nameof(StoredAuditEntry.PreviousHash), new byte[32]); break;
            case "entry removed": _entries.RemoveAt(0); _files = [FileRow(preparers: [DecisionScene.Submitter.UserId])]; break;
            case "evidence where none belongs":
                Append(DecisionScene.Creator, AuditAction.ScreeningListPublished, _lists.Single(), null, "Published", new byte[32]);
                break;
            case "points": Change(assessment, nameof(RiskAssessment.Points), 99); break;
            case "tier copy": Change(file, nameof(AuditedFile.Tier), DueDiligenceTier.Simplified); break;
            case "list removed": _lists = []; break;
            case "run removed": _runs = []; break;
            case "assessment removed": _assessments = []; break;
            case "case outcome": Change(reviewCase, nameof(ReviewCase.Outcome), ReviewOutcome.Dismissed); break;
            case "case status": Change(reviewCase, nameof(ReviewCase.Status), ReviewCaseStatus.Open); break;
            case "case opening": Change(reviewCase, nameof(ReviewCase.OpenedAt), reviewCase.OpenedAt.AddSeconds(1)); break;
            case "case starter": Change(reviewCase, nameof(ReviewCase.StartedBy), _other); break;
            case "case finisher": Change(reviewCase, nameof(ReviewCase.FinishedBy), _other); break;
            case "case moved": Change(reviewCase, nameof(ReviewCase.CustomerFileId), _other); break;
            case "case removed": _cases = []; break;
            case "decision statement": Change(_decision, nameof(CustomerFileDecision.Statement), false); break;
            case "decision removed": _decisions = []; break;
            case "file status": Change(file, nameof(AuditedFile.Status), CustomerFileStatus.Rejected); break;
            case "file review": Change(file, nameof(AuditedFile.NextReviewOn), new DateOnly(2030, 1, 1)); break;
            case "file removed": _files = []; break;
            case "preparer removed": _files = [FileRow(preparers: [DecisionScene.Creator.UserId])]; break;
            case "submitter": Change(file, nameof(AuditedFile.SubmittedBy), _other); break;
            case "submission time": Change(file, nameof(AuditedFile.SubmittedAt), file.SubmittedAt!.Value.AddSeconds(1)); break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }

        Assert.Equal(expected, Codes(Run()));
    }

    /// <summary>Whoever rebuilds the chain can write anything, but not make a person decide on their own work.</summary>
    [Theory]
    [InlineData(0, "Preparers preparers_differ,FourEyes four_eyes_broken")]
    [InlineData(3, "Cases case_start_differs,FourEyes four_eyes_broken")]
    [InlineData(4, "Cases case_end_differs,FourEyes four_eyes_broken")]
    public void Run_DeciderPreparedOrWorked_BreaksFourEyes(int entry, string expected)
    {
        Change(_entries[entry], nameof(StoredAuditEntry.ActorId), DecisionScene.Reviewer.UserId);
        Rebuild();

        Assert.Equal(expected, Codes(Run()));
    }

    [Fact]
    public void Run_DecisionEntryOfSomebodyElse_IsFoundThroughTheEvidence()
    {
        Change(_entries[5], nameof(StoredAuditEntry.ActorId), _other);
        Rebuild();

        Assert.Equal("Decisions decider_differs", Codes(Run()));
    }

    [Fact]
    public void Run_CaseThatWasNotNeeded_IsFound()
    {
        var clean = new DecisionScene().Submit();
        var (run, assessment) = (clean.Basis.Run!, clean.Basis.Assessment!);
        Change(_cases[0], nameof(ReviewCase.RiskAssessmentId), assessment.Id);
        (_runs, _assessments, _files) = ([run], [assessment], []);

        Assert.Contains("Cases case_not_needed", Codes(Run()), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_UnknownActionWithACorrectHash_KeepsTheChain()
    {
        AppendText("FutureAction", _scene.File.Id, "Approved");
        _unreadable.Add(new UnreadableRow(AuditedRow.AuditEntry, 7, _scene.File.Id, null, IsLeftOut: false));

        var result = Run();

        Assert.Equal("StoredValues unreadable_value", Codes(result));
        Assert.Equal("FileStates 1,Preparers 1,FourEyes 1", NotChecked(result));
    }

    /// <summary>The next entry is not blamed for the one that is not there, and a gap beside it is still found.</summary>
    [Theory]
    [InlineData(false, "StoredValues unreadable_value")]
    [InlineData(true, "StoredValues unreadable_value,Chain chain_broken")]
    public void Run_EntryLeftOut_StartsTheLinkAgain(bool withGap, string expected)
    {
        _unreadable.Add(new UnreadableRow(AuditedRow.AuditEntry, 3, _cases[0].Id, null, IsLeftOut: true));
        _entries.RemoveAt(2);
        if (withGap)
        {
            _entries.RemoveAt(2);
        }

        var result = Run();

        Assert.Equal(expected, Codes(result));
        Assert.Equal("Chain 1,Cases 1,FourEyes 1", NotChecked(result));
    }

    [Theory]
    [InlineData(AuditedRow.ScreeningRun, "Assessments 2,Cases 1,FourEyes 2")]
    [InlineData(AuditedRow.RiskAssessment, "Assessments 3,Cases 2,Decisions 1,FileStates 1,FourEyes 2")]
    [InlineData(AuditedRow.ReviewCase, "Cases 3,FourEyes 2")]
    [InlineData(AuditedRow.Decision, "Decisions 2,FileStates 1")]
    [InlineData(AuditedRow.CustomerFile, "Assessments 1,FileStates 1,Preparers 1")]
    public void Run_RowLeftOut_CountsWhatItCouldNotCheckAndBlamesNoOtherRow(AuditedRow row, string expected)
    {
        var id = row switch
        {
            AuditedRow.ScreeningRun => Take(ref _runs).Id,
            AuditedRow.RiskAssessment => Take(ref _assessments).Id,
            AuditedRow.ReviewCase => Take(ref _cases).Id,
            AuditedRow.Decision => Take(ref _decisions).Id,
            _ => Take(ref _files).Id,
        };
        _unreadable.Add(new UnreadableRow(row, null, id, _scene.File.Id, IsLeftOut: true));

        var result = Run();

        Assert.Equal("StoredValues unreadable_value", Codes(result));
        Assert.Equal(expected, NotChecked(result));
    }

    [Fact]
    public void Run_KeptHead_MatchesChangedOrBeyondTheEnd()
    {
        var kept = new AuditHead(6, Digest.From(_entries[5].Hash));

        Assert.Empty(Run(kept).Failures);
        Assert.Equal(AuditCheckGroup.Head, Run(kept).Groups[^1].Group);
        Assert.Equal("Head head_changed", Codes(Run(new AuditHead(5, kept.Hash))));
        Assert.Equal("Head head_missing", Codes(Run(new AuditHead(7, kept.Hash))));
    }

    [Fact]
    public void Run_Cancelled_Stops()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => AuditCheck.Run(Snapshot(), null, cancellation.Token));
    }

    [Theory]
    [InlineData(32, true)]
    [InlineData(31, false)]
    [InlineData(33, false)]
    [InlineData(0, false)]
    public void Digest_FromStoredBytes_KeepsOnlyARealHash(int length, bool isKept)
    {
        var bytes = Enumerable.Range(1, length).Select(value => (byte)value).ToArray();

        Assert.Equal(isKept, Digest.From(bytes).ToString() == Convert.ToHexStringLower(bytes));
        Assert.NotEqual(default, Digest.From(bytes));
    }

    private AuditCheckResult Run(AuditHead? kept = null) => AuditCheck.Run(Snapshot(), kept, TestContext.Current.CancellationToken);

    private AuditSnapshot Snapshot() => new()
    {
        Entries = [.. _entries.Select(AuditedEntry.From)],
        Files = _files,
        Assessments = [.. _assessments.Select(item => AuditedAssessment.From(_runs.SingleOrDefault(run => run.Id == item.ScreeningRunId), item))],
        Cases = [.. _cases.Select(AuditedCase.From)],
        Decisions = [.. _decisions.Select(AuditedDecision.From)],
        ListIds = _lists,
        Unreadable = _unreadable,
    };

    private AuditedFile FileRow(IReadOnlyCollection<Guid>? preparers = null)
    {
        var file = _scene.File;
        return new AuditedFile
        {
            Id = file.Id,
            Status = file.Status,
            Tier = file.Tier,
            Points = file.Points,
            SubmittedBy = file.SubmittedBy,
            SubmittedAt = file.SubmittedAt,
            NextReviewOn = file.NextReviewOn,
            Preparers = preparers ?? [.. file.Preparers.Select(preparer => preparer.UserId)],
        };
    }

    private void Append(Actor actor, AuditAction action, Guid entity, string? before, string? after, byte[]? evidence = null)
    {
        var type = action is AuditAction.ScreeningListPublished ? nameof(ScreeningListVersion)
            : action is AuditAction.ReviewCaseOpened or AuditAction.ReviewCaseStarted or AuditAction.ReviewCaseFinished ? nameof(ReviewCase)
            : nameof(CustomerFile);
        var link = _entries.Count == 0 ? null : new AuditLink(_entries[^1].Sequence, _entries[^1].Hash);
        var entry = AuditEntry.Append(link, new AuditFact(DecisionScene.Now, actor, action, type, entity, before, after, EvidenceHash: evidence));
        _entries.Add(Stored(entry.Sequence, entry.ActorId, entry.Action.ToString(), type, entity, before, after, evidence, entry.PreviousHash, entry.Hash));
    }

    private void AppendText(string action, Guid entity, string after)
    {
        _entries.Add(Stored(
            _entries.Count + 1, _other, action, nameof(CustomerFile), entity, null, after, null, _entries[^1].Hash, new byte[32]));
        Rebuild();
    }

    /// <summary>As somebody would who can write the whole table.</summary>
    private void Rebuild()
    {
        var previous = new byte[32];
        foreach (var entry in _entries)
        {
            Change(entry, nameof(StoredAuditEntry.PreviousHash), previous);
            previous = entry.ComputeHash();
            Change(entry, nameof(StoredAuditEntry.Hash), previous);
        }
    }

    private static StoredAuditEntry Stored(
        long sequence, Guid actor, string action, string type, Guid entity, string? before, string? after, byte[]? evidence, byte[] previous, byte[] hash) => new()
        {
            Sequence = sequence,
            Format = AuditEntry.CurrentFormat,
            Time = DecisionScene.Now,
            ActorId = actor,
            ActorRoles = action == "FutureAction" ? "Analyst" : RolesOf(actor),
            Action = action,
            EntityType = type,
            EntityId = entity,
            StateBefore = before,
            StateAfter = after,
            ListVersion = null,
            PolicyVersion = null,
            EvidenceHash = evidence,
            PreviousHash = previous,
            Hash = hash,
        };

    private static string RolesOf(Guid actor) =>
        actor == DecisionScene.Reviewer.UserId || actor == DecisionScene.Finisher.UserId ? "Reviewer" : "Analyst";

    private static T Take<T>(ref List<T> rows)
    {
        var row = rows.Single();
        rows = [];
        return row;
    }

    private static string Codes(AuditCheckResult result) =>
        string.Join(',', result.Failures.OrderBy(failure => failure.Group).Select(failure => $"{failure.Group} {failure.Code}"));

    private static string NotChecked(AuditCheckResult result) =>
        string.Join(',', result.Groups.Where(group => group.NotChecked > 0).Select(group => $"{group.Group} {group.NotChecked}"));

    private static void Change(object row, string property, object? value) => row.GetType().GetProperty(property)!.SetValue(row, value);
}
