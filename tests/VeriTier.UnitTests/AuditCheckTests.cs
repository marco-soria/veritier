using VeriTier.Application.Audit;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Retention;
using VeriTier.Domain.Reviews;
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
    private List<FileReview> _reviews = [];
    private List<FileComparison> _comparisons = [];
    private List<FileClosure> _closures = [];
    private List<FileErasure> _erasures = [];
    private List<AuditedFile> _files;
    private HashSet<Guid> _lists;
    private bool _isOfOneFile;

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

    /// <summary>Entry 7 starts a review of the approved file.</summary>
    [Fact]
    public void Run_CorrectReview_HasNoFailureAndChecksEverything()
    {
        StartReview();

        var result = Run();

        Assert.Empty(result.Failures);
        Assert.All(result.Groups, group => Assert.Equal((0, 0), (group.Failures, group.NotChecked)));
    }

    [Theory]
    [InlineData("reason", "Reviews review_changed,Reviews review_unmatched")]
    [InlineData("date", "Reviews review_changed,Reviews review_unmatched")]
    [InlineData("starter", "Reviews review_changed,Reviews review_unmatched")]
    [InlineData("removed", "Reviews review_unmatched,FileStates file_state_differs")]
    [InlineData("never started", "Chain chain_broken,Chain entry_changed,Reviews review_unmatched,FileStates file_state_differs,Preparers preparers_differ")]
    [InlineData("file status", "FileStates file_state_differs")]
    [InlineData("file review", "FileStates next_review_differs")]
    [InlineData("preparer removed", "Preparers preparers_differ")]
    public void Run_OneChangeOfAReview_GivesItsCodes(string change, string expected)
    {
        StartReview();
        switch (change)
        {
            case "reason": Change(_reviews[0], nameof(FileReview.Reason), ReviewReason.Due); break;
            case "date": Change(_reviews[0], nameof(FileReview.DueOn), new DateOnly(2030, 1, 1)); break;
            case "starter": Change(_reviews[0], nameof(FileReview.StartedBy), _other); break;
            case "removed": _reviews = []; break;
            case "never started":
                // An approved file, and an entry that says otherwise.
                (_reviews, _files) = ([], [FileRow()]);
                Change(_files[0], nameof(AuditedFile.Status), CustomerFileStatus.Approved);
                _files = [With(_files[0], [.. _files[0].Preparers.Where(id => id != DecisionScene.Analyst.UserId)])];
                Change(_entries[6], nameof(StoredAuditEntry.PreviousHash), new byte[32]);
                break;
            case "file status": Change(_files[0], nameof(AuditedFile.Status), CustomerFileStatus.Approved); break;
            case "file review": Change(_files[0], nameof(AuditedFile.NextReviewOn), null); break;
            case "preparer removed": _files = [With(_files[0], [.. _files[0].Preparers.Where(id => id != DecisionScene.Analyst.UserId)])]; break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }

        Assert.Equal(expected, Codes(Run()));
    }

    [Fact]
    public void Run_ReviewEntryOfSomebodyElse_IsFoundThroughTheEvidence()
    {
        StartReview();
        Change(_entries[6], nameof(StoredAuditEntry.ActorId), _other);
        Rebuild();

        Assert.Equal("Reviews starter_differs,Preparers preparers_differ", Codes(Run()));
    }

    /// <summary>Whoever started a review never decides on the file, also after the next submission.</summary>
    [Fact]
    public void Run_StarterDecidesTheNextRound_BreaksFourEyes()
    {
        StartReview();
        Assert.Equal("", Codes(Run()));
        SubmitAgain();
        Assert.Equal("", Codes(Run()));
        var decision = _scene.Decide(DecisionKind.Approve, actor: DecisionScene.User(0xa8, Role.Analyst)).Value;
        _decisions.Add(decision);
        _files = [FileRow()];
        Append(DecisionScene.User(0xa8, Role.Analyst), AuditAction.CustomerFileApproved, _scene.File.Id, "Submitted", "Approved", DecisionEvidence.ComputeHash(decision));
        Assert.Equal("", Codes(Run()));

        Change(decision, nameof(CustomerFileDecision.DecidedBy), DecisionScene.Analyst.UserId);
        Change(_entries[^1], nameof(StoredAuditEntry.ActorId), DecisionScene.Analyst.UserId);
        Change(_entries[^1], nameof(StoredAuditEntry.EvidenceHash), DecisionEvidence.ComputeHash(decision));
        Rebuild();

        Assert.Equal("FourEyes four_eyes_broken", Codes(Run()));
    }

    /// <summary>A request for information during a review ends the date of the earlier approval.</summary>
    [Fact]
    public void Run_InformationRequestedInAReview_ExpectsNoDateUntilTheNextApproval()
    {
        StartReview();
        SubmitAgain();
        var decision = _scene.Decide(DecisionKind.RequestInformation, DecisionReason.Identity).Value;
        _decisions.Add(decision);
        Append(DecisionScene.Reviewer, AuditAction.InformationRequested, _scene.File.Id, "Submitted", "InformationRequested", DecisionEvidence.ComputeHash(decision));
        _files = [FileRow()];
        Assert.Equal("", Codes(Run()));

        SubmitAgain("InformationRequested");
        Assert.Null(_files[0].NextReviewOn);
        Assert.Equal("", Codes(Run()));

        Change(_files[0], nameof(AuditedFile.NextReviewOn), _decision.NextReviewOn);
        Assert.Equal("FileStates next_review_differs", Codes(Run()));
    }

    /// <summary>The file was approved, in review or waiting before; whoever closed it is no preparer of it.</summary>
    [Theory]
    [InlineData("nothing", "")]
    [InlineData("nothing, from a review", "")]
    [InlineData("reason", "Closures closure_changed,Closures closure_unmatched")]
    [InlineData("time", "Closures closure_changed,Closures closure_unmatched")]
    [InlineData("removed", "Closures closure_unmatched,FileStates file_state_differs")]
    [InlineData("entry of somebody else", "Closures closer_differs")]
    [InlineData("file status", "FileStates file_state_differs")]
    [InlineData("file time", "FileStates update_time_differs")]
    [InlineData("unreadable", "StoredValues unreadable_value")]
    public void Run_OneChangeOfAClosing_GivesItsCodes(string change, string expected)
    {
        if (change == "nothing, from a review")
        {
            StartReview();
        }

        CloseFile();
        switch (change)
        {
            case "reason": Change(_closures[0], nameof(FileClosure.Reason), ClosureReason.EndedByUs); break;
            case "time": Change(_closures[0], nameof(FileClosure.ClosedAt), DecisionScene.Now.AddDays(-9)); break;
            case "removed": _closures = []; break;
            case "entry of somebody else":
                Change(_entries[^1], nameof(StoredAuditEntry.ActorId), _other);
                Rebuild();
                break;
            case "file status": Change(_files[0], nameof(AuditedFile.Status), CustomerFileStatus.Approved); break;
            case "file time": Change(_files[0], nameof(AuditedFile.UpdatedAt), DecisionScene.Now.AddDays(-9)); break;
            case "unreadable":
                _unreadable.Add(new UnreadableRow(AuditedRow.Closure, null, Take(ref _closures).Id, _scene.File.Id, IsLeftOut: true));
                break;
        }

        var result = Run();

        Assert.Equal(expected, Codes(result));
        Assert.Equal(change == "unreadable" ? "Closures 2,FileStates 1" : "", NotChecked(result));
    }

    /// <summary>A file that was closed after a review and a comparison, and then erased.</summary>
    [Theory]
    [InlineData("nothing", "")]
    [InlineData("record", "Erasures erasure_changed,Erasures erasure_counts_differ,Erasures erasure_unmatched,FourEyes four_eyes_unproven")]
    [InlineData("day", "Erasures erasure_changed,Erasures erasure_unmatched,FourEyes four_eyes_unproven")]
    [InlineData("record removed", "Cases case_end_unmatched,Cases case_deleted,Erasures erasure_unmatched,FourEyes four_eyes_unproven")]
    [InlineData("entry of somebody else", "Erasures eraser_differs")]
    [InlineData("count that does not fit", "Erasures erasure_counts_differ")]
    [InlineData("decision left", "Erasures erased_rows_left")]
    [InlineData("run left", "Erasures erased_rows_left")]
    [InlineData("value back", "Erasures erased_values_left")]
    [InlineData("tier back", "Erasures erased_values_left")]
    [InlineData("status", "FileStates file_state_differs")]
    [InlineData("time", "FileStates update_time_differs")]
    [InlineData("entry before it removed", "Chain chain_broken,Erasures erasure_counts_differ")]
    [InlineData("never recorded", "Chain chain_broken,Chain entry_changed,Assessments assessment_missing,Cases case_end_unmatched,Cases case_deleted,Decisions decision_unmatched,Comparisons comparison_unmatched,Closures closure_unmatched,Erasures erasure_missing,FourEyes four_eyes_unproven")]
    public void Run_OneChangeOfAnErasure_GivesItsCodes(string change, string expected)
    {
        var (run, decision) = (_runs[0], _decisions[0]);
        CompareFile();
        CloseFile();
        EraseFile();
        switch (change)
        {
            case "nothing": break;
            case "record": Change(_erasures[0], nameof(FileErasure.Decisions), 2); break;
            case "day": Change(_erasures[0], nameof(FileErasure.StartedOn), new DateOnly(2030, 1, 1)); break;
            case "record removed": _erasures = []; break;
            case "entry of somebody else":
                Change(_entries[^1], nameof(StoredAuditEntry.ActorId), _other);
                Rebuild();
                break;
            case "count that does not fit":
                // The code wrote it, so the evidence agrees.
                Change(_erasures[0], nameof(FileErasure.Comparisons), 0);
                Change(_entries[^1], nameof(StoredAuditEntry.EvidenceHash), ErasureEvidence.ComputeHash(_erasures[0]));
                Rebuild();
                break;
            case "decision left": _decisions = [decision]; break;
            case "run left": _runs = [run]; break;
            case "value back": Change(_files[0], nameof(AuditedFile.HasData), true); break;
            case "tier back": Change(_files[0], nameof(AuditedFile.Tier), DueDiligenceTier.Simplified); break;
            case "status": Change(_files[0], nameof(AuditedFile.Status), CustomerFileStatus.Closed); break;
            case "time": Change(_files[0], nameof(AuditedFile.UpdatedAt), DecisionScene.Now); break;
            case "entry before it removed": _entries.RemoveAt(6); break;
            case "never recorded":
                _erasures = [];
                _entries.RemoveAt(_entries.Count - 1);
                Change(_entries[^1], nameof(StoredAuditEntry.PreviousHash), new byte[32]);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }

        var result = Run();

        Assert.Equal(expected, Codes(result));
        // Without its assessment the decision that was left cannot be checked.
        Assert.Equal(change == "decision left" ? "Decisions 1" : change == "never recorded" ? "Assessments 1,FileStates 1,FourEyes 1" : "", NotChecked(result));
    }

    /// <summary>Its cases are not known then, so nobody says that they were deleted.</summary>
    [Fact]
    public void Run_ErasureLeftOut_IsCountedAndBlamesNoOtherRow()
    {
        EraseFile();
        _unreadable.Add(new UnreadableRow(AuditedRow.Erasure, null, Take(ref _erasures).CustomerFileId, _scene.File.Id, IsLeftOut: true));

        var result = Run();

        Assert.Equal("StoredValues unreadable_value", Codes(result));
        Assert.Equal("Cases 2,Erasures 2,FourEyes 1", NotChecked(result));
    }

    /// <summary>The person who worked on a case decides on the file, and the rows that said so are gone.</summary>
    [Fact]
    public void Run_ErasedFileDecidedByTheOneWhoWorkedOnItsCase_BreaksFourEyes()
    {
        CloseFile();
        EraseFile();
        Change(_entries[5], nameof(StoredAuditEntry.ActorId), DecisionScene.Starter.UserId);
        Rebuild();

        Assert.Equal("FourEyes four_eyes_broken", Codes(Run()));
    }

    /// <summary>The entries of other files are not there, so the links say nothing. A changed entry is still found.</summary>
    [Fact]
    public void Run_SnapshotOfOneFile_IgnoresTheLinksOnly()
    {
        _entries.RemoveAt(3);
        Assert.Equal("Chain chain_broken,Cases case_start_differs", Codes(Run()));
        _isOfOneFile = true;
        Assert.Equal("Cases case_start_differs", Codes(Run()));

        Change(_entries[0], nameof(StoredAuditEntry.ActorRoles), "Admin");
        Assert.Equal("Chain entry_changed,Cases case_start_differs", Codes(Run()));
    }

    /// <summary>Whoever compared a file is no preparer of it, and it changes nothing that another group looks at.</summary>
    [Theory]
    [InlineData("nothing", "")]
    [InlineData("count", "Comparisons comparison_changed,Comparisons comparison_unmatched")]
    [InlineData("hit", "Comparisons comparison_changed,Comparisons comparison_unmatched")]
    [InlineData("person", "Comparisons comparison_changed,Comparisons comparison_unmatched")]
    [InlineData("time", "Comparisons comparison_changed,Comparisons comparison_unmatched")]
    [InlineData("removed", "Comparisons comparison_unmatched")]
    [InlineData("entry of somebody else", "Comparisons comparer_differs")]
    [InlineData("list removed", "Assessments list_missing")]
    [InlineData("four eyes", "")]
    public void Run_OneChangeOfAComparison_GivesItsCodes(string change, string expected)
    {
        CompareFile();
        switch (change)
        {
            case "nothing": break;
            case "count": Change(_comparisons[0], nameof(FileComparison.NewHits), 0); break;
            case "hit": Change(_comparisons[0].Hits.Single(), nameof(ComparedHit.Novelty), HitNovelty.Known); break;
            case "person": Change(_comparisons[0], nameof(FileComparison.ComparedBy), _other); break;
            case "time": Change(_comparisons[0], nameof(FileComparison.ComparedAt), DecisionScene.Now.AddSeconds(1)); break;
            case "removed": _comparisons = []; break;
            case "entry of somebody else": Change(_entries[6], nameof(StoredAuditEntry.ActorId), _other); Rebuild(); break;
            case "list removed": _lists.Remove(_comparisons[0].ScreeningListId); break;
            case "four eyes":
                // The one who compared it decides on the next submission.
                StartReviewBy(DecisionScene.Submitter);
                SubmitAgain();
                var decision = _scene.Decide(DecisionKind.Approve, actor: DecisionScene.Analyst).Value;
                _decisions.Add(decision);
                _files = [FileRow()];
                Append(DecisionScene.Analyst, AuditAction.CustomerFileApproved, _scene.File.Id, "Submitted", "Approved", DecisionEvidence.ComputeHash(decision));
                break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }

        Assert.Equal(expected, Codes(Run()));
    }

    [Fact]
    public void Run_ComparisonLeftOut_IsCountedAndBlamesNoOtherRow()
    {
        CompareFile();
        _unreadable.Add(new UnreadableRow(AuditedRow.Comparison, null, Take(ref _comparisons).Id, _scene.File.Id, IsLeftOut: true));

        var result = Run();

        Assert.Equal("StoredValues unreadable_value", Codes(result));
        Assert.Equal("Comparisons 2", NotChecked(result));
    }

    [Fact]
    public void Run_ReviewLeftOut_IsCountedAndBlamesNoOtherRow()
    {
        StartReview();
        _unreadable.Add(new UnreadableRow(AuditedRow.Review, null, Take(ref _reviews).Id, _scene.File.Id, IsLeftOut: true));

        var result = Run();

        Assert.Equal("StoredValues unreadable_value", Codes(result));
        Assert.Equal("Reviews 2,FileStates 1", NotChecked(result));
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

    /// <summary>Whoever rebuilds the chain can add an entry that a stored row seems to confirm.</summary>
    [Theory]
    [InlineData(1, "Assessments assessment_missing")]
    [InlineData(5, "Decisions decision_unmatched")]
    public void Run_EntryCopied_IsFound(int index, string expected)
    {
        var entry = _entries[index];
        _entries.Insert(index + 1, Stored(
            0, entry.ActorId, entry.Action, entry.EntityType, entry.EntityId, entry.StateBefore, entry.StateAfter, entry.EvidenceHash,
            new byte[32], new byte[32]));
        for (var position = 0; position < _entries.Count; position++)
        {
            Change(_entries[position], nameof(StoredAuditEntry.Sequence), position + 1L);
        }

        Rebuild();

        Assert.Equal(expected, Codes(Run()));
    }

    /// <summary>Every combination of rows that are there, missing or unreadable, with each entry in turn missing or not.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Run_RowsNotChecked_AlwaysComeWithAFailure(bool inReview)
    {
        if (inReview)
        {
            StartReview();
        }

        AuditedRow[] kinds =
            [AuditedRow.ScreeningRun, AuditedRow.RiskAssessment, AuditedRow.ReviewCase, AuditedRow.Decision, AuditedRow.CustomerFile];
        if (inReview)
        {
            kinds = [.. kinds, AuditedRow.Review];
        }

        var states3 = (int)Math.Pow(3, kinds.Length);
        var full = (_runs, _assessments, _cases, _decisions, _files, _reviews);
        Guid[] ids = [_runs[0].Id, _assessments[0].Id, _cases[0].Id, _decisions[0].Id, _files[0].Id, .. _reviews.Select(review => review.Id)];
        StoredAuditEntry[] entries = [.. _entries];
        var withRowsNotChecked = 0;
        for (var combination = 0; combination < states3 * (entries.Length + 1); combination++)
        {
            (_runs, _assessments, _cases, _decisions, _files, _reviews) = full;
            _unreadable.Clear();
            _entries.Clear();
            _entries.AddRange(entries.Where((_, index) => index != combination / states3));
            var states = combination % states3;
            for (var kind = 0; kind < kinds.Length; kind++, states /= 3)
            {
                if (states % 3 == 0)
                {
                    continue;
                }

                _ = kinds[kind] switch
                {
                    AuditedRow.ScreeningRun => Take(ref _runs).Id,
                    AuditedRow.RiskAssessment => Take(ref _assessments).Id,
                    AuditedRow.ReviewCase => Take(ref _cases).Id,
                    AuditedRow.Decision => Take(ref _decisions).Id,
                    AuditedRow.Review => Take(ref _reviews).Id,
                    _ => Take(ref _files).Id,
                };
                if (states % 3 == 2)
                {
                    _unreadable.Add(new UnreadableRow(kinds[kind], null, ids[kind], _scene.File.Id, IsLeftOut: true));
                }
            }

            var result = Run();
            if (result.Groups.Any(group => group.NotChecked > 0))
            {
                withRowsNotChecked++;
                Assert.True(result.Failures.Count > 0, $"Combination {combination}: {NotChecked(result)}");
            }
        }

        Assert.True(withRowsNotChecked > 1000);
    }

    /// <summary>The limit of the detailed list never cuts what somebody asked about.</summary>
    [Fact]
    public async Task Report_MoreFailuresThanTheLimit_StartsWithTheKeptHead()
    {
        _entries.Clear();
        for (var sequence = 1; sequence <= AuditCheckReport.MaxFailures + 50; sequence++)
        {
            _entries.Add(Stored(sequence, _other, "FutureAction", "FutureThing", _other, null, "Future", null, new byte[32], new byte[32]));
        }

        (_runs, _assessments, _cases, _decisions, _files, _lists) = ([], [], [], [], [], []);
        var check = new CheckAuditTrail(new Source(Snapshot()), new AuditCheckGate(), TimeProvider.System);

        var report = (await check.ExecuteAsync(
            new KeptHeadInput { Sequence = 9999, Hash = new string('a', 64) }, TestContext.Current.CancellationToken)).Value;

        Assert.True(report.FailureCount > AuditCheckReport.MaxFailures);
        Assert.Equal(AuditCheckReport.MaxFailures, report.Failures.Count);
        Assert.Equal(("Head", "head_missing", 9999), (report.Failures[0].Group, report.Failures[0].Code, report.Failures[0].Sequence));
        Assert.DoesNotContain("Head", report.Failures.Skip(1).Select(failure => failure.Group));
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

    private sealed class Source(AuditSnapshot snapshot) : IAuditSnapshotSource
    {
        public Task<AuditSnapshot> ReadFileAsync(Guid customerFileId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AuditSnapshot> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(snapshot);
    }

    private AuditCheckResult Run(AuditHead? kept = null) => AuditCheck.Run(Snapshot(), kept, TestContext.Current.CancellationToken);

    private AuditSnapshot Snapshot() => new()
    {
        Entries = [.. _entries.Select(AuditedEntry.From)],
        Files = _files,
        Assessments = [.. _assessments.Select(item => AuditedAssessment.From(_runs.SingleOrDefault(run => run.Id == item.ScreeningRunId), item))],
        Cases = [.. _cases.Select(AuditedCase.From)],
        Decisions = [.. _decisions.Select(AuditedDecision.From)],
        Reviews = [.. _reviews.Select(AuditedReview.From)],
        Comparisons = [.. _comparisons.Select(AuditedComparison.From)],
        Closures = [.. _closures.Select(AuditedClosure.From)],
        Erasures = [.. _erasures.Select(AuditedErasure.From)],
        ErasedFilesWithRuns = [.. _runs.Select(run => run.CustomerFileId).Where(file => _erasures.Any(item => item.CustomerFileId == file))],
        ListIds = _lists,
        Unreadable = _unreadable,
        IsOfOneFile = _isOfOneFile,
    };

    /// <summary>Entry 7 compares the approved file. The list has nobody like the customer.</summary>
    private void CompareFile()
    {
        var list = ScreeningListVersion.Publish(
            new Guid("00000000-0000-4000-8000-0000000000b2"), 8, "next", new DateOnly(2026, 12, 24),
            [ScreeningEntry.Create("NEW-1", "Pep", "Zorvan Quillmar", [], null, [])], DecisionScene.Now);
        var comparison = FileComparison.Compare(
            Guid.NewGuid(), _scene.File, (_runs[0], _assessments[0], _scene.Basis.List!), list, DecisionScene.Analyst, DecisionScene.Now);
        _comparisons = [comparison];
        _lists.Add(list.Id);
        Append(DecisionScene.Analyst, AuditAction.ApprovedFileScreened, _scene.File.Id, "Approved", "Approved", ComparisonEvidence.ComputeHash(comparison));
    }

    private void CloseFile()
    {
        var before = _scene.File.Status.ToString();
        var closure = FileClosure.Close(
            Guid.NewGuid(), _scene.File, _scene.File.Version, ClosureReason.CustomerRequest, DecisionScene.Analyst, DecisionScene.Now).Value;
        _closures = [closure];
        Append(DecisionScene.Analyst, AuditAction.CustomerFileClosed, _scene.File.Id, before, "Closed", ClosureEvidence.ComputeHash(closure));
        _files = [FileRow()];
    }

    /// <summary>Eight days later, by an admin.</summary>
    private void EraseFile()
    {
        var admin = DecisionScene.User(0xad, Role.Admin);
        var file = _scene.File;
        var before = file.Status.ToString();
        var now = DecisionScene.Now.AddDays(8);
        if (file.Status != CustomerFileStatus.Closed)
        {
            CloseFile();
            before = file.Status.ToString();
        }

        var rows = new ErasedRows(_assessments.Count, [.. _cases.Select(item => item.Id)], _decisions.Count, _reviews.Count, _comparisons.Count);
        var erasure = FileErasure.Erase(file, rows, onRequest: false, admin, now).Value;
        _erasures = [erasure];
        (_runs, _assessments, _cases, _decisions, _reviews, _comparisons, _closures) = ([], [], [], [], [], [], []);
        Append(admin, AuditAction.CustomerFileErased, file.Id, before, "Erased", ErasureEvidence.ComputeHash(erasure), now);
        _files = [FileRow()];
    }

    private void StartReview() => StartReviewBy(DecisionScene.Analyst);

    private void StartReviewBy(Actor actor)
    {
        var review = FileReview.Start(
            Guid.NewGuid(), _scene.File, _assessments[0].Id, 0, _scene.File.Version, ReviewReason.RequestedEarly, actor, DecisionScene.Now).Value;
        _reviews = [review];
        Append(actor, AuditAction.ReviewStarted, _scene.File.Id, "Approved", "InReview", ReviewEvidence.ComputeHash(review));
        _files = [FileRow()];
    }

    /// <summary>Without a hit, so there is no case.</summary>
    private void SubmitAgain(string from = "InReview")
    {
        _scene.Submit();
        var (run, assessment) = (_scene.Basis.Run!, _scene.Basis.Assessment!);
        // The ids of the scene are random, and the check needs them in the order of creation.
        Change(assessment, nameof(RiskAssessment.Id), new Guid($"ffffffff-ffff-7fff-bfff-{_assessments.Count:x12}"));
        _runs.Add(run);
        _assessments.Add(assessment);
        _lists.Add(run.ScreeningListId);
        Append(DecisionScene.Submitter, AuditAction.CustomerFileSubmitted, _scene.File.Id, from, "Submitted", AssessmentEvidence.ComputeHash(run, assessment));
        _files = [FileRow()];
    }

    private static AuditedFile With(AuditedFile file, IReadOnlyCollection<Guid> preparers) => new()
    {
        Id = file.Id,
        Status = file.Status,
        Tier = file.Tier,
        Points = file.Points,
        HasData = file.HasData,
        UpdatedAt = file.UpdatedAt,
        SubmittedBy = file.SubmittedBy,
        SubmittedAt = file.SubmittedAt,
        NextReviewOn = file.NextReviewOn,
        Preparers = preparers,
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
            HasData = file.Status != CustomerFileStatus.Erased,
            UpdatedAt = file.UpdatedAt,
            SubmittedBy = file.SubmittedBy,
            SubmittedAt = file.SubmittedAt,
            NextReviewOn = file.NextReviewOn,
            Preparers = preparers ?? [.. file.Preparers.Select(preparer => preparer.UserId)],
        };
    }

    private void Append(Actor actor, AuditAction action, Guid entity, string? before, string? after, byte[]? evidence = null, DateTimeOffset? time = null)
    {
        var type = action is AuditAction.ScreeningListPublished ? nameof(ScreeningListVersion)
            : action is AuditAction.ReviewCaseOpened or AuditAction.ReviewCaseStarted or AuditAction.ReviewCaseFinished ? nameof(ReviewCase)
            : nameof(CustomerFile);
        var link = _entries.Count == 0 ? null : new AuditLink(_entries[^1].Sequence, _entries[^1].Hash);
        var entry = AuditEntry.Append(link, new AuditFact(time ?? DecisionScene.Now, actor, action, type, entity, before, after, EvidenceHash: evidence));
        _entries.Add(Stored(entry.Sequence, entry.ActorId, entry.Action.ToString(), type, entity, before, after, evidence, entry.PreviousHash, entry.Hash));
        Change(_entries[^1], nameof(StoredAuditEntry.Time), entry.Time);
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
        actor == DecisionScene.Reviewer.UserId || actor == DecisionScene.Finisher.UserId ? "Reviewer"
            : actor == new Guid("00000000-0000-4000-8000-0000000000ad") ? "Admin" : "Analyst";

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
