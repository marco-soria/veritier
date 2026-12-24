using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Retention;
using Codes = VeriTier.Domain.Audit.AuditFailureCodes;

namespace VeriTier.Domain.Audit;

/// <summary>
/// Compares the audit trail with the rest of the database (ADR-0018). A row that a step needs and that is unreadable or
/// missing makes the step count what it could not check: it never passes in silence, blames another row or throws. Whenever
/// a step counts one, some step has a failure.
/// </summary>
public sealed class AuditCheck
{
    private static readonly Dictionary<AuditAction, DecisionKind> _decisionKinds = new()
    {
        [AuditAction.CustomerFileApproved] = DecisionKind.Approve,
        [AuditAction.CustomerFileRejected] = DecisionKind.Reject,
        [AuditAction.InformationRequested] = DecisionKind.RequestInformation,
    };

    private readonly AuditSnapshot _data;
    private readonly List<AuditFailure> _failures = [];
    private readonly Dictionary<AuditCheckGroup, int> _notChecked = [];

    private readonly Dictionary<Guid, AuditedAssessment> _assessments;
    private readonly Dictionary<Guid, AuditedAssessment> _newest;
    private readonly Dictionary<Guid, AuditedCase> _cases;
    private readonly ILookup<Guid, AuditedEntry> _entriesOf;

    /// <summary>What an entry with an unknown action or an unreadable time is about.</summary>
    private readonly HashSet<Guid> _withUnreadableEntry;
    private readonly ILookup<AuditedRow, UnreadableRow> _leftOut;

    /// <summary>Rows that were left out, and runs and assessments that something names and that are not there.</summary>
    private readonly HashSet<(AuditedRow Row, Guid Id)> _unusable;
    private readonly HashSet<(AuditedRow Row, Guid File)> _filesOfUnusable;

    private readonly HashSet<Guid> _filesWithoutAssessment = [];
    private readonly HashSet<Guid> _leftOutAssessments;

    /// <summary>Files with the record or the entry of an erasure: their rows are gone. One without the other is a failure of its own.</summary>
    private readonly HashSet<Guid> _erased;

    /// <summary>The removed cases with their file, from the records.</summary>
    private readonly Dictionary<Guid, AuditedErasure> _erasedCases = [];

    /// <summary>The evidence in the entries, by the action and what they are about.</summary>
    private readonly HashSet<(AuditAction Action, Guid Id, Digest Hash)> _evidence;

    private AuditCheck(AuditSnapshot data)
    {
        _data = data;
        _assessments = data.Assessments.ToDictionary(item => item.Id);
        // Ids sort by creation.
        _newest = data.Assessments.GroupBy(item => item.CustomerFileId).ToDictionary(group => group.Key, group => group.MaxBy(item => item.Id)!);
        _cases = data.Cases.ToDictionary(item => item.Id);
        _entriesOf = data.Entries.ToLookup(entry => entry.EntityId);
        _withUnreadableEntry = [.. data.Unreadable.Where(row => row.Row == AuditedRow.AuditEntry).Select(row => row.Id)];
        _leftOut = data.Unreadable.Where(row => row.IsLeftOut).ToLookup(row => row.Row);
        _unusable = [.. data.Unreadable.Where(row => row.IsLeftOut).Select(row => (row.Row, row.Id))];
        _filesOfUnusable = [.. data.Unreadable.Where(row => row is { IsLeftOut: true, CustomerFileId: not null }).Select(row => (row.Row, row.CustomerFileId!.Value))];
        _evidence = [.. data.Entries.Where(entry => entry is { Action: not null, Evidence: not null })
            .Select(entry => (entry.Action!.Value, entry.EntityId, entry.Evidence!.Value))];
        _leftOutAssessments = [.. _leftOut[AuditedRow.RiskAssessment].Select(row => row.CustomerFileId!.Value)];
        _erased = [.. data.Erasures.Select(item => item.CustomerFileId), .. _leftOut[AuditedRow.Erasure].Select(row => row.CustomerFileId!.Value),
            .. EntriesWith(AuditAction.CustomerFileErased).Select(entry => entry.EntityId)];
        foreach (var erasure in data.Erasures)
        {
            foreach (var id in erasure.CaseIds)
            {
                _erasedCases.TryAdd(id, erasure);
            }
        }

        FindMissing();
    }

    /// <param name="keptHead">The head of an earlier check, which must still be in place.</param>
    /// <exception cref="OperationCanceledException">Between two groups.</exception>
    public static AuditCheckResult Run(AuditSnapshot snapshot, AuditHead? keptHead, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var check = new AuditCheck(snapshot);
        List<(AuditCheckGroup Group, Action Run)> groups =
        [
            (AuditCheckGroup.StoredValues, check.CheckStoredValues),
            (AuditCheckGroup.Chain, check.CheckChain),
            (AuditCheckGroup.Assessments, check.CheckAssessments),
            (AuditCheckGroup.Cases, check.CheckCases),
            (AuditCheckGroup.Decisions, check.CheckDecisions),
            (AuditCheckGroup.Reviews, check.CheckReviews),
            (AuditCheckGroup.Comparisons, check.CheckComparisons),
            (AuditCheckGroup.Closures, check.CheckClosures),
            (AuditCheckGroup.Erasures, check.CheckErasures),
            (AuditCheckGroup.FileStates, check.CheckFileStates),
            (AuditCheckGroup.Preparers, check.CheckPreparers),
            (AuditCheckGroup.FourEyes, check.CheckFourEyes),
        ];
        if (keptHead is not null)
        {
            groups.Add((AuditCheckGroup.Head, () => check.CheckHead(keptHead)));
        }

        foreach (var (_, run) in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            run();
        }

        var failures = check._failures.CountBy(failure => failure.Group).ToDictionary();
        return new AuditCheckResult(
            [.. groups.Select(item => new AuditGroupResult(
                item.Group, failures.GetValueOrDefault(item.Group), check._notChecked.GetValueOrDefault(item.Group)))],
            check._failures);
    }

    /// <summary>Reports what is missing once, in the group that it belongs to. The others count what they could not check.</summary>
    private void FindMissing()
    {
        const AuditCheckGroup group = AuditCheckGroup.Assessments;
        foreach (var item in _data.Assessments.Where(item => item.Run is null))
        {
            if (_unusable.Add((AuditedRow.ScreeningRun, item.ScreeningRunId)))
            {
                _filesOfUnusable.Add((AuditedRow.ScreeningRun, item.CustomerFileId));
                Fail(group, Codes.RunMissing, null, AuditSubject.CustomerFile, item.CustomerFileId);
            }
        }

        // A file with more submissions than assessments. CheckAssessments names the entry.
        var rows = _data.Assessments.Select(item => item.CustomerFileId)
            .Concat(_leftOut[AuditedRow.RiskAssessment].Select(row => row.CustomerFileId!.Value)).CountBy(file => file).ToDictionary();
        var missing = EntriesWith(AuditAction.CustomerFileSubmitted).CountBy(entry => entry.EntityId)
            .Where(item => item.Value > rows.GetValueOrDefault(item.Key) && !_erased.Contains(item.Key)).Select(item => item.Key).ToHashSet();
        _filesWithoutAssessment.UnionWith(missing);
        var named = _data.Cases.Select(item => (item.RiskAssessmentId, item.CustomerFileId))
            .Concat(_data.Decisions.Select(item => (item.RiskAssessmentId, item.CustomerFileId)))
            .Concat(_data.Reviews.Select(item => (item.RiskAssessmentId, item.CustomerFileId)))
            .Concat(_data.Comparisons.Select(item => (item.RiskAssessmentId, item.CustomerFileId)));
        foreach (var (assessment, file) in named.Where(item => !_assessments.ContainsKey(item.RiskAssessmentId)))
        {
            // Of an erased file it is gone as it should be, and what names it is reported as a row that was left.
            if (_unusable.Add((AuditedRow.RiskAssessment, assessment)) && !_erased.Contains(file) && missing.Add(file))
            {
                Fail(group, Codes.AssessmentMissing, null, AuditSubject.CustomerFile, file);
            }
        }

        _filesOfUnusable.UnionWith(missing.Select(file => (AuditedRow.RiskAssessment, file)));
    }

    private void CheckStoredValues()
    {
        foreach (var row in _data.Unreadable)
        {
            var (subject, id) = row.Row switch
            {
                AuditedRow.AuditEntry => (SubjectOf(row.Id), (Guid?)row.Id),
                AuditedRow.CustomerFile => (AuditSubject.CustomerFile, row.Id),
                AuditedRow.ReviewCase => (AuditSubject.ReviewCase, row.Id),
                AuditedRow.ScreeningList => (AuditSubject.ScreeningListVersion, row.Id),
                _ => (AuditSubject.CustomerFile, row.CustomerFileId),
            };
            Fail(AuditCheckGroup.StoredValues, Codes.UnreadableValue, row.Sequence, subject, id);
        }
    }

    private void CheckChain()
    {
        const AuditCheckGroup group = AuditCheckGroup.Chain;
        var leftOut = _leftOut[AuditedRow.AuditEntry].Select(row => row.Sequence!.Value).ToHashSet();
        NotChecked(group, leftOut.Count);
        long last = 0;
        var previous = default(Digest);
        foreach (var entry in _data.Entries)
        {
            var expected = last + 1;
            while (leftOut.Contains(expected))
            {
                expected++;
            }

            // After an entry that was left out, its hash is not known here: the link starts again.
            if (!_data.IsOfOneFile && (entry.Sequence != expected || (expected == last + 1 && entry.PreviousHash != previous)))
            {
                Fail(group, Codes.ChainBroken, entry);
            }

            if (!entry.IsIntact)
            {
                Fail(group, Codes.EntryChanged, entry);
            }

            if (entry is { Evidence: not null, Action: { } action }
                && action is not (AuditAction.CustomerFileSubmitted or AuditAction.ReviewCaseFinished or AuditAction.ReviewStarted
                    or AuditAction.ApprovedFileScreened or AuditAction.CustomerFileClosed or AuditAction.CustomerFileErased)
                && !_decisionKinds.ContainsKey(action))
            {
                Fail(group, Codes.UnexpectedEvidence, entry);
            }

            (last, previous) = (entry.Sequence, entry.Hash);
        }
    }

    private void CheckAssessments()
    {
        const AuditCheckGroup group = AuditCheckGroup.Assessments;
        NotChecked(group, _leftOut[AuditedRow.RiskAssessment].Count());
        var matched = new HashSet<(Guid, Digest)>();
        var withoutRun = new HashSet<Guid>();
        foreach (var assessment in _data.Assessments)
        {
            var file = assessment.CustomerFileId;
            if (assessment.Run is null)
            {
                withoutRun.Add(file);
                NotChecked(group);
                continue;
            }

            Match(group, Codes.AssessmentChanged, AuditAction.CustomerFileSubmitted, file, assessment.Run.Evidence, matched, AuditSubject.CustomerFile);
        }

        FindUnmatched(
            group, file => _filesWithoutAssessment.Contains(file) ? Codes.AssessmentMissing : Codes.SubmissionUnmatched,
            AuditAction.CustomerFileSubmitted, matched,
            file => withoutRun.Contains(file) || _leftOutAssessments.Contains(file));

        // An unreadable list is still there.
        var lists = _data.Assessments.Where(item => item.Run is not null).Select(item => item.Run!.ScreeningListId)
            .Concat(_data.Comparisons.Select(item => item.ScreeningListId))
            .Concat(EntriesWith(AuditAction.ScreeningListPublished).Select(entry => entry.EntityId))
            .Where(id => !_data.ListIds.Contains(id)).Distinct();
        foreach (var id in lists)
        {
            Fail(group, Codes.ListMissing, null, AuditSubject.ScreeningListVersion, id);
        }

        // The copy of the tier on the file.
        NotChecked(group, _leftOut[AuditedRow.CustomerFile].Count());
        foreach (var file in _data.Files)
        {
            if (_erased.Contains(file.Id))
            {
                // CheckErasures looks at what is left.
                continue;
            }

            if (HasUnusable(AuditedRow.RiskAssessment, file.Id))
            {
                NotChecked(group);
                continue;
            }

            var newest = _newest.GetValueOrDefault(file.Id);
            Expect((file.Tier, file.Points) == (newest?.Tier, newest?.Points), group, Codes.TierCopyDiffers, AuditSubject.CustomerFile, file.Id);
        }
    }

    private void CheckCases()
    {
        const AuditCheckGroup group = AuditCheckGroup.Cases;
        NotChecked(group, _leftOut[AuditedRow.ReviewCase].Count() + _leftOut[AuditedRow.RiskAssessment].Count());

        // Every assessment that needs a case has one, and no other has.
        var withCase = _data.Cases.Select(item => item.RiskAssessmentId).ToHashSet();
        foreach (var assessment in _data.Assessments.Where(item => !withCase.Contains(item.Id)))
        {
            if (assessment.Run is null
                || (assessment.Run.NeedsCase && HasUnusable(AuditedRow.ReviewCase, assessment.CustomerFileId)))
            {
                NotChecked(group);
            }
            else
            {
                Expect(!assessment.Run.NeedsCase, group, Codes.CaseMissing, AuditSubject.CustomerFile, assessment.CustomerFileId);
            }
        }

        var matched = new HashSet<(Guid, Digest)>();
        foreach (var item in _data.Cases)
        {
            CheckAssessmentOf(item);
            if (item.FinishedAt is not null)
            {
                Match(group, Codes.CaseChanged, AuditAction.ReviewCaseFinished, item.Id, item.Evidence, matched, AuditSubject.ReviewCase);
            }

            CheckEntriesOf(item);
        }

        FindUnmatched(group, _ => Codes.CaseEndUnmatched, AuditAction.ReviewCaseFinished, matched, id => IsUnusable(AuditedRow.ReviewCase, id));
        foreach (var id in _data.Entries.Where(entry => entry.Subject == AuditSubject.ReviewCase).Select(entry => entry.EntityId).Distinct()
            .Where(id => !_cases.ContainsKey(id) && !IsUnusable(AuditedRow.ReviewCase, id) && !_erasedCases.ContainsKey(id)))
        {
            // It can be one of a record that nobody can read.
            if (_leftOut[AuditedRow.Erasure].Any())
            {
                NotChecked(group);
                continue;
            }

            Fail(group, Codes.CaseDeleted, null, AuditSubject.ReviewCase, id);
        }
    }

    private void CheckAssessmentOf(AuditedCase item)
    {
        const AuditCheckGroup group = AuditCheckGroup.Cases;
        if (!_assessments.TryGetValue(item.RiskAssessmentId, out var assessment))
        {
            NotChecked(group);
        }
        else if (assessment.CustomerFileId != item.CustomerFileId)
        {
            Fail(group, Codes.CaseMoved, null, AuditSubject.ReviewCase, item.Id);
        }
        else if (assessment.Run is { } run)
        {
            Expect(run.NeedsCase, group, Codes.CaseNotNeeded, AuditSubject.ReviewCase, item.Id);
        }
        else
        {
            NotChecked(group);
        }
    }

    /// <summary>What a case says about itself.</summary>
    private void CheckEntriesOf(AuditedCase item)
    {
        const AuditCheckGroup group = AuditCheckGroup.Cases;
        if (_withUnreadableEntry.Contains(item.Id))
        {
            NotChecked(group);
            return;
        }

        var own = _entriesOf[item.Id].ToArray();
        var opening = Only(own, AuditAction.ReviewCaseOpened);
        var start = Only(own, AuditAction.ReviewCaseStarted);
        var end = Only(own, AuditAction.ReviewCaseFinished);
        Expect(own.LastOrDefault()?.StateAfter == item.Status.ToString(), Codes.CaseStateDiffers);
        Expect(opening?.Time == item.OpenedAt, Codes.CaseOpeningDiffers);
        Expect((start?.ActorId, start?.Time) == (item.StartedBy, item.StartedAt), Codes.CaseStartDiffers);
        Expect((end?.ActorId, end?.Time) == (item.FinishedBy, item.FinishedAt), Codes.CaseEndDiffers);
        Expect(end?.StateAfter == item.Outcome?.ToString(), Codes.CaseOutcomeDiffers);

        // Two of one kind are as wrong as none.
        static AuditedEntry? Only(AuditedEntry[] entries, AuditAction action) =>
            entries.Where(entry => entry.Action == action).ToArray() is [var only] ? only : null;

        void Expect(bool isTrue, string code) => this.Expect(isTrue, group, code, AuditSubject.ReviewCase, item.Id);
    }

    private void CheckDecisions()
    {
        const AuditCheckGroup group = AuditCheckGroup.Decisions;
        NotChecked(group, _leftOut[AuditedRow.Decision].Count());
        var byEvidence = new Dictionary<(AuditAction, Guid, Digest), AuditedDecision>();
        foreach (var kind in _decisionKinds)
        {
            var matched = new HashSet<(Guid, Digest)>();
            foreach (var decision in _data.Decisions.Where(item => item.Kind == kind.Value))
            {
                byEvidence[(kind.Key, decision.CustomerFileId, decision.Evidence)] = decision;
                Match(group, Codes.DecisionChanged, kind.Key, decision.CustomerFileId, decision.Evidence, matched, AuditSubject.CustomerFile);
            }

            FindUnmatched(group, _ => Codes.DecisionUnmatched, kind.Key, matched, file => HasUnusable(AuditedRow.Decision, file));
        }

        // The evidence names who and when, and so does the entry.
        foreach (var entry in _data.Entries.Where(entry => entry is { Action: not null, Evidence: not null }))
        {
            if (byEvidence.TryGetValue((entry.Action!.Value, entry.EntityId, entry.Evidence!.Value), out var decision)
                && (decision.DecidedBy, decision.DecidedAt) != (entry.ActorId, entry.Time))
            {
                Fail(group, Codes.DeciderDiffers, entry);
            }
        }

        // What they were based on.
        NotChecked(group, _data.Decisions.Count(item => !_assessments.ContainsKey(item.RiskAssessmentId)));
    }

    private void CheckReviews()
    {
        const AuditCheckGroup group = AuditCheckGroup.Reviews;
        NotChecked(group, _leftOut[AuditedRow.Review].Count());
        var byEvidence = new Dictionary<(Guid, Digest), AuditedReview>();
        var matched = new HashSet<(Guid, Digest)>();
        foreach (var review in _data.Reviews)
        {
            byEvidence[(review.CustomerFileId, review.Evidence)] = review;
            Match(group, Codes.ReviewChanged, AuditAction.ReviewStarted, review.CustomerFileId, review.Evidence, matched, AuditSubject.CustomerFile);
        }

        FindUnmatched(group, _ => Codes.ReviewUnmatched, AuditAction.ReviewStarted, matched, file => HasUnusable(AuditedRow.Review, file));

        // The evidence names who and when, and so does the entry.
        foreach (var entry in EntriesWith(AuditAction.ReviewStarted).Where(entry => entry.Evidence is not null))
        {
            if (byEvidence.TryGetValue((entry.EntityId, entry.Evidence!.Value), out var review)
                && (review.StartedBy, review.StartedAt) != (entry.ActorId, entry.Time))
            {
                Fail(group, Codes.StarterDiffers, entry);
            }
        }

        // What they reviewed.
        NotChecked(group, _data.Reviews.Count(item => !_assessments.ContainsKey(item.RiskAssessmentId)));
    }

    /// <summary>A comparison changes nothing in the file, so no other group depends on it.</summary>
    private void CheckComparisons()
    {
        const AuditCheckGroup group = AuditCheckGroup.Comparisons;
        NotChecked(group, _leftOut[AuditedRow.Comparison].Count());
        var byEvidence = new Dictionary<(Guid, Digest), AuditedComparison>();
        var matched = new HashSet<(Guid, Digest)>();
        foreach (var comparison in _data.Comparisons)
        {
            byEvidence[(comparison.CustomerFileId, comparison.Evidence)] = comparison;
            Match(
                group, Codes.ComparisonChanged, AuditAction.ApprovedFileScreened, comparison.CustomerFileId, comparison.Evidence, matched,
                AuditSubject.CustomerFile);
        }

        FindUnmatched(
            group, _ => Codes.ComparisonUnmatched, AuditAction.ApprovedFileScreened, matched, file => HasUnusable(AuditedRow.Comparison, file));

        // The evidence names who and when, and so does the entry.
        foreach (var entry in EntriesWith(AuditAction.ApprovedFileScreened).Where(entry => entry.Evidence is not null))
        {
            if (byEvidence.TryGetValue((entry.EntityId, entry.Evidence!.Value), out var comparison)
                && (comparison.ComparedBy, comparison.ComparedAt) != (entry.ActorId, entry.Time))
            {
                Fail(group, Codes.ComparerDiffers, entry);
            }
        }

        // The approval that they were compared with.
        NotChecked(group, _data.Comparisons.Count(item => !_assessments.ContainsKey(item.RiskAssessmentId)));
    }

    private void CheckClosures()
    {
        const AuditCheckGroup group = AuditCheckGroup.Closures;
        NotChecked(group, _leftOut[AuditedRow.Closure].Count());
        var byEvidence = new Dictionary<(Guid, Digest), AuditedClosure>();
        var matched = new HashSet<(Guid, Digest)>();
        foreach (var closure in _data.Closures)
        {
            byEvidence[(closure.CustomerFileId, closure.Evidence)] = closure;
            Match(group, Codes.ClosureChanged, AuditAction.CustomerFileClosed, closure.CustomerFileId, closure.Evidence, matched, AuditSubject.CustomerFile);
        }

        FindUnmatched(group, _ => Codes.ClosureUnmatched, AuditAction.CustomerFileClosed, matched, file => HasUnusable(AuditedRow.Closure, file));

        // The evidence names who and when, and so does the entry.
        foreach (var entry in EntriesWith(AuditAction.CustomerFileClosed).Where(entry => entry.Evidence is not null))
        {
            if (byEvidence.TryGetValue((entry.EntityId, entry.Evidence!.Value), out var closure)
                && (closure.ClosedBy, closure.ClosedAt) != (entry.ActorId, entry.Time))
            {
                Fail(group, Codes.CloserDiffers, entry);
            }
        }
    }

    /// <summary>What can still be proven about an erased file (ADR-0022). Its earlier evidence cannot be compared any more.</summary>
    private void CheckErasures()
    {
        const AuditCheckGroup group = AuditCheckGroup.Erasures;
        NotChecked(group, _leftOut[AuditedRow.Erasure].Count());
        var records = _data.Erasures.ToDictionary(item => item.CustomerFileId);
        var matched = new HashSet<(Guid, Digest)>();
        foreach (var erasure in _data.Erasures)
        {
            var file = erasure.CustomerFileId;
            Match(group, Codes.ErasureChanged, AuditAction.CustomerFileErased, file, erasure.Evidence, matched, AuditSubject.CustomerFile);
            if (_withUnreadableEntry.Contains(file) || erasure.CaseIds.Any(_withUnreadableEntry.Contains))
            {
                NotChecked(group);
                continue;
            }

            int Count(Func<AuditAction, bool> isCounted) => _entriesOf[file].Count(entry => entry.Action is { } action && isCounted(action));
            Expect(
                Count(action => action == AuditAction.CustomerFileSubmitted) == erasure.Assessments
                    && Count(_decisionKinds.ContainsKey) == erasure.Decisions
                    && Count(action => action == AuditAction.ReviewStarted) == erasure.Reviews
                    && Count(action => action == AuditAction.ApprovedFileScreened) == erasure.Comparisons
                    && erasure.CaseIds.All(id => _erasedCases[id] == erasure && _entriesOf[id].Any(entry => entry.Action == AuditAction.ReviewCaseOpened)),
                group, Codes.ErasureCountsDiffer, AuditSubject.CustomerFile, file);
        }

        FindUnmatched(group, _ => Codes.ErasureUnmatched, AuditAction.CustomerFileErased, matched, file => HasUnusable(AuditedRow.Erasure, file));
        foreach (var entry in EntriesWith(AuditAction.CustomerFileErased))
        {
            if (records.TryGetValue(entry.EntityId, out var erasure) && entry.Evidence == erasure.Evidence
                && (erasure.ErasedBy, erasure.ErasedAt) != (entry.ActorId, entry.Time))
            {
                Fail(group, Codes.EraserDiffers, entry);
            }
        }

        var withRows = _data.Assessments.Select(item => item.CustomerFileId)
            .Concat(_data.Cases.Select(item => item.CustomerFileId))
            .Concat(_data.Decisions.Select(item => item.CustomerFileId))
            .Concat(_data.Reviews.Select(item => item.CustomerFileId))
            .Concat(_data.Comparisons.Select(item => item.CustomerFileId))
            .Concat(_data.Closures.Select(item => item.CustomerFileId))
            .Concat(_data.ErasedFilesWithRuns)
            .Concat(_data.Unreadable.Where(row => row.Row is not (AuditedRow.CustomerFile or AuditedRow.Erasure) && row.CustomerFileId is not null)
                .Select(row => row.CustomerFileId!.Value))
            .ToHashSet();
        foreach (var file in _erased.Where(withRows.Contains))
        {
            Fail(group, Codes.ErasedRowsLeft, null, AuditSubject.CustomerFile, file);
        }

        foreach (var file in _data.Files)
        {
            if (_erased.Contains(file.Id))
            {
                Expect(
                    !file.HasData && file is { Tier: null, Points: null, NextReviewOn: null },
                    group, Codes.ErasedValuesLeft, AuditSubject.CustomerFile, file.Id);
            }
            else
            {
                Expect(file.HasData, group, Codes.ErasureMissing, AuditSubject.CustomerFile, file.Id);
            }
        }
    }

    private void CheckFileStates()
    {
        const AuditCheckGroup group = AuditCheckGroup.FileStates;
        NotChecked(group, _leftOut[AuditedRow.CustomerFile].Count());
        var decisions = _data.Decisions.ToLookup(item => item.RiskAssessmentId);
        // Ids of assessments sort by creation, and each has one decision at most.
        var lastDecisions = _data.Decisions.GroupBy(item => item.CustomerFileId)
            .ToDictionary(group => group.Key, group => group.MaxBy(item => item.RiskAssessmentId)!);
        var reviewed = _data.Reviews.Select(item => item.RiskAssessmentId).ToHashSet();
        var closed = _data.Closures.Select(item => item.CustomerFileId).ToHashSet();
        foreach (var file in _data.Files)
        {
            var isErased = _erased.Contains(file.Id);
            if (_withUnreadableEntry.Contains(file.Id)
                || (!isErased
                    && (HasUnusable(AuditedRow.Closure, file.Id)
                        || HasUnusable(AuditedRow.RiskAssessment, file.Id)
                        || HasUnusable(AuditedRow.Decision, file.Id)
                        || HasUnusable(AuditedRow.Review, file.Id))))
            {
                NotChecked(group);
                continue;
            }

            var newest = _newest.GetValueOrDefault(file.Id);
            var decision = newest is null ? null : decisions[newest.Id].FirstOrDefault();
            var expected = newest is null ? CustomerFileStatus.Draft
                : decision is null ? CustomerFileStatus.Submitted
                : decision.Kind == DecisionKind.Approve && reviewed.Contains(newest.Id) ? CustomerFileStatus.InReview
                : CustomerFileDecision.StatusAfter(decision.Kind);
            if (closed.Contains(file.Id) && FileClosure.CanEndFrom(expected))
            {
                expected = CustomerFileStatus.Closed;
            }

            if (isErased)
            {
                expected = CustomerFileStatus.Erased;
            }

            Expect(
                file.Status == expected && _entriesOf[file.Id].LastOrDefault()?.StateAfter == file.Status.ToString(),
                group, Codes.FileStateDiffers, AuditSubject.CustomerFile, file.Id);
            // A file that is submitted again after a review keeps the date of its approval until the next decision.
            Expect(isErased || file.NextReviewOn == lastDecisions.GetValueOrDefault(file.Id)?.NextReviewOn, group, Codes.NextReviewDiffers, AuditSubject.CustomerFile, file.Id);
            // Another time would start the period until the erasure on another day. A comparison does not change the file.
            Expect(
                _entriesOf[file.Id].LastOrDefault(entry => entry.Action != AuditAction.ApprovedFileScreened)?.Time == file.UpdatedAt,
                group, Codes.UpdateTimeDiffers, AuditSubject.CustomerFile, file.Id);
        }

        var files = _data.Files.Select(file => file.Id).ToHashSet();
        foreach (var id in _data.Entries.Where(entry => entry.Subject == AuditSubject.CustomerFile).Select(entry => entry.EntityId).Distinct()
            .Where(id => !files.Contains(id) && !IsUnusable(AuditedRow.CustomerFile, id)))
        {
            Fail(group, Codes.FileMissing, null, AuditSubject.CustomerFile, id);
        }
    }

    /// <summary>Four-eyes reads the preparers, so a deleted one would let a person decide on their own work.</summary>
    private void CheckPreparers()
    {
        const AuditCheckGroup group = AuditCheckGroup.Preparers;
        NotChecked(group, _leftOut[AuditedRow.CustomerFile].Count());
        foreach (var file in _data.Files)
        {
            if (_withUnreadableEntry.Contains(file.Id))
            {
                NotChecked(group);
                continue;
            }

            var prepared = _entriesOf[file.Id].Where(entry => IsPreparation(entry.Action)).ToArray();
            var submission = prepared.LastOrDefault(entry => entry.Action == AuditAction.CustomerFileSubmitted);
            Expect(
                prepared.Select(entry => entry.ActorId).ToHashSet().SetEquals(file.Preparers),
                group, Codes.PreparersDiffer, AuditSubject.CustomerFile, file.Id);
            Expect(
                (submission?.ActorId, submission?.Time) == (file.SubmittedBy, file.SubmittedAt),
                group, Codes.SubmissionDiffers, AuditSubject.CustomerFile, file.Id);
        }
    }

    /// <summary>
    /// From the trail. An entry of a case has no file: the case names it, and the link counts only while the evidence of the
    /// submission and of the finished case covers it.
    /// </summary>
    private void CheckFourEyes()
    {
        const AuditCheckGroup group = AuditCheckGroup.FourEyes;
        var filesOfCases = _data.Cases.Where(HasProvenFile).ToDictionary(item => item.Id, item => item.CustomerFileId);
        foreach (var (id, erasure) in _erasedCases.Where(item => HasEvidence(AuditAction.CustomerFileErased, item.Value.CustomerFileId, item.Value.Evidence)))
        {
            filesOfCases.TryAdd(id, erasure.CustomerFileId);
        }

        // Who worked there is not known.
        var uncertain = _data.Cases.Where(item => _withUnreadableEntry.Contains(item.Id)).Select(item => item.CustomerFileId)
            .Concat(_withUnreadableEntry).ToHashSet();
        var involved = new HashSet<(Guid User, Guid File)>();
        var unproven = new HashSet<Guid>();
        foreach (var entry in _data.Entries)
        {
            if (IsPreparation(entry.Action))
            {
                involved.Add((entry.ActorId, entry.EntityId));
            }
            else if (entry.Action is AuditAction.ReviewCaseStarted or AuditAction.ReviewCaseFinished)
            {
                if (filesOfCases.TryGetValue(entry.EntityId, out var file))
                {
                    involved.Add((entry.ActorId, file));
                }
                else if (unproven.Add(entry.EntityId))
                {
                    if (CanProveFile(entry.EntityId))
                    {
                        Fail(group, Codes.FourEyesUnproven, null, AuditSubject.ReviewCase, entry.EntityId);
                    }
                    else
                    {
                        NotChecked(group);
                    }
                }
            }
            else if (entry.Action is { } action && _decisionKinds.ContainsKey(action))
            {
                if (involved.Contains((entry.ActorId, entry.EntityId)))
                {
                    Fail(group, Codes.FourEyesBroken, entry);
                }
                else if (uncertain.Contains(entry.EntityId)
                    || HasUnusable(AuditedRow.ReviewCase, entry.EntityId)
                    || HasUnusable(AuditedRow.RiskAssessment, entry.EntityId)
                    || HasUnusable(AuditedRow.ScreeningRun, entry.EntityId))
                {
                    NotChecked(group);
                }
            }
        }
    }

    private bool HasProvenFile(AuditedCase item) =>
        _assessments.TryGetValue(item.RiskAssessmentId, out var assessment)
        && assessment.CustomerFileId == item.CustomerFileId
        && assessment.Run is { } run
        && HasEvidence(AuditAction.CustomerFileSubmitted, item.CustomerFileId, run.Evidence)
        && (item.FinishedAt is null || HasEvidence(AuditAction.ReviewCaseFinished, item.Id, item.Evidence));

    /// <summary>False when what would prove it is unreadable or missing, which is reported on its own.</summary>
    private bool CanProveFile(Guid caseId)
    {
        if (!_cases.TryGetValue(caseId, out var item))
        {
            return !IsUnusable(AuditedRow.ReviewCase, caseId) && !_leftOut[AuditedRow.Erasure].Any();
        }

        return !_withUnreadableEntry.Contains(caseId)
            && !_withUnreadableEntry.Contains(item.CustomerFileId)
            && !IsUnusable(AuditedRow.RiskAssessment, item.RiskAssessmentId)
            && !(_assessments.TryGetValue(item.RiskAssessmentId, out var assessment)
                && IsUnusable(AuditedRow.ScreeningRun, assessment.ScreeningRunId));
    }

    private void CheckHead(AuditHead kept)
    {
        if (_leftOut[AuditedRow.AuditEntry].Any(row => row.Sequence == kept.Sequence))
        {
            NotChecked(AuditCheckGroup.Head);
            return;
        }

        var entry = _data.Entries.FirstOrDefault(entry => entry.Sequence == kept.Sequence);
        if (entry is null)
        {
            Fail(AuditCheckGroup.Head, Codes.HeadMissing, kept.Sequence, null, null);
        }
        else if (entry.Hash != kept.Hash)
        {
            Fail(AuditCheckGroup.Head, Codes.HeadChanged, entry);
        }
    }

    /// <summary>Looks for the entry that has the evidence of a stored row.</summary>
    private void Match(
        AuditCheckGroup group, string code, AuditAction action, Guid entity, Digest evidence, HashSet<(Guid, Digest)> matched, AuditSubject subject)
    {
        if (HasEvidence(action, entity, evidence))
        {
            matched.Add((entity, evidence));
        }
        else if (_withUnreadableEntry.Contains(entity))
        {
            NotChecked(group);
        }
        else
        {
            Fail(group, code, null, subject, entity);
        }
    }

    /// <summary>The other direction: entries whose evidence no stored row has.</summary>
    private void FindUnmatched(
        AuditCheckGroup group, Func<Guid, string> codeOf, AuditAction action, HashSet<(Guid, Digest)> matched, Func<Guid, bool> isUnusable)
    {
        foreach (var entry in EntriesWith(action))
        {
            // Evidence has ids, so a row accounts for one entry: a second one with the same evidence was copied.
            if (matched.Remove((entry.EntityId, entry.Evidence.GetValueOrDefault())))
            {
                continue;
            }

            // CheckErasures counts these. The entry of the erasure itself has its record.
            if (action != AuditAction.CustomerFileErased && (_erased.Contains(entry.EntityId) || _erasedCases.ContainsKey(entry.EntityId)))
            {
                continue;
            }

            if (isUnusable(entry.EntityId) || (action == AuditAction.ReviewCaseFinished && _leftOut[AuditedRow.Erasure].Any() && !_cases.ContainsKey(entry.EntityId)))
            {
                NotChecked(group);
            }
            else
            {
                Fail(group, codeOf(entry.EntityId), entry);
            }
        }
    }

    private static bool IsPreparation(AuditAction? action) =>
        action is AuditAction.CustomerFileCreated or AuditAction.CustomerFileEdited or AuditAction.CustomerFileSubmitted
            or AuditAction.ReviewStarted;

    private IEnumerable<AuditedEntry> EntriesWith(AuditAction action) =>
        _data.Entries.Where(entry => entry.Action == action);

    private bool HasEvidence(AuditAction action, Guid id, Digest hash) => _evidence.Contains((action, id, hash));

    private bool IsUnusable(AuditedRow row, Guid id) => _unusable.Contains((row, id));

    /// <summary>A row of this kind that belongs to the file is unreadable or missing.</summary>
    private bool HasUnusable(AuditedRow row, Guid file) => _filesOfUnusable.Contains((row, file));

    private void NotChecked(AuditCheckGroup group, int count = 1) =>
        _notChecked[group] = _notChecked.GetValueOrDefault(group) + count;

    private void Expect(bool isTrue, AuditCheckGroup group, string code, AuditSubject subject, Guid id)
    {
        if (!isTrue)
        {
            Fail(group, code, null, subject, id);
        }
    }

    private void Fail(AuditCheckGroup group, string code, AuditedEntry entry) =>
        Fail(group, code, entry.Sequence, entry.Subject, entry.EntityId);

    // Without a known subject there is no id either: nothing could be done with it.
    private void Fail(AuditCheckGroup group, string code, long? sequence, AuditSubject? subject, Guid? id) =>
        _failures.Add(new AuditFailure(group, code, sequence, subject, subject is null ? null : id));

    private AuditSubject? SubjectOf(Guid id) => _entriesOf[id].FirstOrDefault(entry => entry.Subject is not null)?.Subject;
}
