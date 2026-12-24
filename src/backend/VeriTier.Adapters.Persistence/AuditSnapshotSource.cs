using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using VeriTier.Application.Audit;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Retention;
using VeriTier.Domain.Reviews;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.Persistence;

/// <summary>Reads what the check compares in one snapshot (ADR-0018).</summary>
internal sealed class AuditSnapshotSource(VeriTierDbContext database) : IAuditSnapshotSource
{
    private const int PageSize = 1000;

    /// <summary>For each statement of a whole check. It reads every table, so the limit of a request is too short.</summary>
    private const int CheckCommandSeconds = 30;

    // What the check reads of a file. Its other columns are personal, or say nothing about the trail.
    private static readonly string[] _neededOfFiles =
    [
        nameof(CustomerFile.Status), nameof(CustomerFile.Tier), nameof(CustomerFile.SubmittedAt), nameof(CustomerFile.NextReviewOn),
        nameof(CustomerFile.UpdatedAt),
    ];

    public Task<AuditSnapshot> ReadAsync(CancellationToken cancellationToken) => ReadAsync(null, cancellationToken);

    public Task<AuditSnapshot> ReadFileAsync(Guid customerFileId, CancellationToken cancellationToken) =>
        ReadAsync(customerFileId, cancellationToken);

    private async Task<AuditSnapshot> ReadAsync(Guid? only, CancellationToken cancellationToken)
    {
        // Every statement sees the same moment, and no write waits for it. Leaving without a commit ends it.
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        await database.Database.ExecuteSqlAsync($"SET TRANSACTION READ ONLY", cancellationToken);
        if (only is null)
        {
            // After the first statement, so that a database that hangs is noticed as soon as in any request.
            database.Database.SetCommandTimeout(CheckCommandSeconds);
        }

        var auditEntries = database.AuditEntries.AsNoTracking();
        var customerFiles = database.CustomerFiles.AsNoTracking();
        var riskAssessments = database.RiskAssessments.AsNoTracking();
        var reviewCases = database.ReviewCases.AsNoTracking();
        var fileDecisions = database.CustomerFileDecisions.AsNoTracking();
        var fileReviews = database.FileReviews.AsNoTracking();
        var fileComparisons = database.FileComparisons.AsNoTracking();
        var fileClosures = database.FileClosures.AsNoTracking();
        var fileErasures = database.FileErasures.AsNoTracking();
        // What an entry can be about.
        Guid[]? subjects = null;
        if (only is { } file)
        {
            subjects = [file, .. await reviewCases.Where(item => item.CustomerFileId == file).Select(item => item.Id).ToListAsync(cancellationToken)];
            auditEntries = auditEntries.Where(item => subjects.Contains(item.EntityId));
            customerFiles = customerFiles.Where(item => item.Id == file);
            riskAssessments = riskAssessments.Where(item => item.CustomerFileId == file);
            reviewCases = reviewCases.Where(item => item.CustomerFileId == file);
            fileDecisions = fileDecisions.Where(item => item.CustomerFileId == file);
            fileReviews = fileReviews.Where(item => item.CustomerFileId == file);
            fileComparisons = fileComparisons.Where(item => item.CustomerFileId == file);
            fileClosures = fileClosures.Where(item => item.CustomerFileId == file);
            fileErasures = fileErasures.Where(item => item.CustomerFileId == file);
        }

        // First: a value that EF Core cannot convert would end the query, and its message repeats the value in the log.
        var found = new Dictionary<AuditedRow, List<Found>>();
        foreach (var (row, type) in new[]
        {
            (AuditedRow.AuditEntry, typeof(AuditEntry)),
            (AuditedRow.CustomerFile, typeof(CustomerFile)),
            (AuditedRow.ScreeningRun, typeof(ScreeningRun)),
            (AuditedRow.RiskAssessment, typeof(RiskAssessment)),
            (AuditedRow.ReviewCase, typeof(ReviewCase)),
            (AuditedRow.Decision, typeof(CustomerFileDecision)),
            (AuditedRow.Review, typeof(FileReview)),
            (AuditedRow.Comparison, typeof(FileComparison)),
            (AuditedRow.Closure, typeof(FileClosure)),
            (AuditedRow.Erasure, typeof(FileErasure)),
            (AuditedRow.ScreeningList, typeof(ScreeningListVersion)),
        })
        {
            // A list belongs to no file.
            found[row] = subjects is not null && row == AuditedRow.ScreeningList
                ? []
                : await FindUnreadableAsync(database.Model.FindEntityType(type)!, subjects, cancellationToken);
        }

        var sequences = found[AuditedRow.AuditEntry].ToDictionary(item => long.Parse(item.Key, null), item => item.IsNeeded);
        var entriesLeftOut = sequences.Where(item => item.Value).Select(item => item.Key).ToArray();
        var runsLeftOut = LeftOut(AuditedRow.ScreeningRun);
        var assessmentsLeftOut = LeftOut(AuditedRow.RiskAssessment);
        var casesLeftOut = LeftOut(AuditedRow.ReviewCase);
        var decisionsLeftOut = LeftOut(AuditedRow.Decision);
        var reviewsLeftOut = LeftOut(AuditedRow.Review);
        var comparisonsLeftOut = LeftOut(AuditedRow.Comparison);
        var closuresLeftOut = LeftOut(AuditedRow.Closure);
        var erasuresLeftOut = LeftOut(AuditedRow.Erasure);
        var filesLeftOut = LeftOut(AuditedRow.CustomerFile);

        var unreadableSequences = sequences.Keys.ToArray();
        var entities = await database.AuditEntries.Where(entry => unreadableSequences.Contains(entry.Sequence))
            .Select(entry => new { entry.Sequence, entry.EntityId }).ToListAsync(cancellationToken);
        UnreadableRow[] unreadable =
        [
            .. entities.Select(item => new UnreadableRow(AuditedRow.AuditEntry, item.Sequence, item.EntityId, null, sequences[item.Sequence])),
            .. found[AuditedRow.CustomerFile].Select(item => Row(AuditedRow.CustomerFile, item, Guid.Parse(item.Key))),
            .. await WithFilesAsync(AuditedRow.ScreeningRun, database.ScreeningRuns.Where(item => runsLeftOut.Contains(item.Id)).Select(item => new Owned(item.Id, item.CustomerFileId))),
            .. await WithFilesAsync(AuditedRow.RiskAssessment, database.RiskAssessments.Where(item => assessmentsLeftOut.Contains(item.Id)).Select(item => new Owned(item.Id, item.CustomerFileId))),
            .. await WithFilesAsync(AuditedRow.ReviewCase, database.ReviewCases.Where(item => casesLeftOut.Contains(item.Id)).Select(item => new Owned(item.Id, item.CustomerFileId))),
            .. await WithFilesAsync(AuditedRow.Decision, database.CustomerFileDecisions.Where(item => decisionsLeftOut.Contains(item.Id)).Select(item => new Owned(item.Id, item.CustomerFileId))),
            .. await WithFilesAsync(AuditedRow.Review, database.FileReviews.Where(item => reviewsLeftOut.Contains(item.Id)).Select(item => new Owned(item.Id, item.CustomerFileId))),
            .. await WithFilesAsync(AuditedRow.Comparison, database.FileComparisons.Where(item => comparisonsLeftOut.Contains(item.Id)).Select(item => new Owned(item.Id, item.CustomerFileId))),
            .. await WithFilesAsync(AuditedRow.Closure, database.FileClosures.Where(item => closuresLeftOut.Contains(item.Id)).Select(item => new Owned(item.Id, item.CustomerFileId))),
            // Its id is the one of the file.
            .. found[AuditedRow.Erasure].Select(item => Row(AuditedRow.Erasure, item, Guid.Parse(item.Key))),
            .. found[AuditedRow.ScreeningList].Select(item => Row(AuditedRow.ScreeningList, item, null)),
        ];

        return new AuditSnapshot
        {
            Unreadable = unreadable,
            Entries = await InPagesAsync(
                (long after) => auditEntries
                    .Where(entry => entry.Sequence > after && !entriesLeftOut.Contains(entry.Sequence))
                    .OrderBy(entry => entry.Sequence).Select(AuditQueries.Stored),
                long.MinValue, entry => entry.Sequence, AuditedEntry.From, cancellationToken),
            Files = await InPagesAsync(
                (Guid after) => customerFiles
                    .Where(file => file.Id > after && !filesLeftOut.Contains(file.Id))
                    .OrderBy(file => file.Id)
                    .Select(file => new AuditedFile
                    {
                        Id = file.Id,
                        Status = file.Status,
                        Tier = file.Tier,
                        Points = file.Points,
                        HasData = file.Person != null || file.Document != null || file.Risk != null,
                        UpdatedAt = file.UpdatedAt,
                        SubmittedBy = file.SubmittedBy,
                        SubmittedAt = file.SubmittedAt,
                        NextReviewOn = file.NextReviewOn,
                        Preparers = file.Preparers.Select(preparer => preparer.UserId).ToList(),
                    }),
                Guid.Empty, file => file.Id, file => file, cancellationToken),
            Assessments = await ReadAssessmentsAsync(riskAssessments, assessmentsLeftOut, runsLeftOut, cancellationToken),
            Cases = await InPagesAsync(
                (Guid after) => reviewCases
                    .Where(item => item.Id > after && !casesLeftOut.Contains(item.Id)).OrderBy(item => item.Id),
                Guid.Empty, item => item.Id, AuditedCase.From, cancellationToken),
            Decisions = await InPagesAsync(
                (Guid after) => fileDecisions
                    .Where(item => item.Id > after && !decisionsLeftOut.Contains(item.Id)).OrderBy(item => item.Id),
                Guid.Empty, item => item.Id, AuditedDecision.From, cancellationToken),
            Reviews = await InPagesAsync(
                (Guid after) => fileReviews
                    .Where(item => item.Id > after && !reviewsLeftOut.Contains(item.Id)).OrderBy(item => item.Id),
                Guid.Empty, item => item.Id, AuditedReview.From, cancellationToken),
            Comparisons = await InPagesAsync(
                (Guid after) => fileComparisons
                    .Where(item => item.Id > after && !comparisonsLeftOut.Contains(item.Id)).OrderBy(item => item.Id),
                Guid.Empty, item => item.Id, AuditedComparison.From, cancellationToken),
            Closures = await InPagesAsync(
                (Guid after) => fileClosures
                    .Where(item => item.Id > after && !closuresLeftOut.Contains(item.Id)).OrderBy(item => item.Id),
                Guid.Empty, item => item.Id, AuditedClosure.From, cancellationToken),
            Erasures = await InPagesAsync(
                (Guid after) => fileErasures
                    .Where(item => item.CustomerFileId > after && !erasuresLeftOut.Contains(item.CustomerFileId)).OrderBy(item => item.CustomerFileId),
                Guid.Empty, item => item.CustomerFileId, AuditedErasure.From, cancellationToken),
            ErasedFilesWithRuns = await database.ScreeningRuns
                .Where(run => fileErasures.Any(item => item.CustomerFileId == run.CustomerFileId))
                .Select(run => run.CustomerFileId).ToListAsync(cancellationToken),
            IsOfOneFile = subjects is not null,
            ListIds = await database.ScreeningLists.Select(list => list.Id).ToHashSetAsync(cancellationToken),
        };

        Guid[] LeftOut(AuditedRow row) => [.. found[row].Where(item => item.IsNeeded).Select(item => Guid.Parse(item.Key))];

        // Everything of these is needed: the evidence covers it.
        async Task<IEnumerable<UnreadableRow>> WithFilesAsync(AuditedRow row, IQueryable<Owned> rows) =>
            (await rows.ToListAsync(cancellationToken)).Select(item => new UnreadableRow(row, null, item.Id, item.FileId, true));

        static UnreadableRow Row(AuditedRow row, Found item, Guid? file) =>
            new(row, null, Guid.Parse(item.Key), file, item.IsNeeded);
    }

    /// <summary>Reduces each page before it reads the next, so that the whole rows are never in memory together.</summary>
    private static async Task<List<TKept>> InPagesAsync<TRow, TKey, TKept>(
        Func<TKey, IQueryable<TRow>> query, TKey first, Func<TRow, TKey> keyOf, Func<TRow, TKept> reduce, CancellationToken cancellationToken)
    {
        var kept = new List<TKept>();
        var after = first;
        while (true)
        {
            var page = await query(after).Take(PageSize).ToListAsync(cancellationToken);
            kept.AddRange(page.Select(reduce));
            if (page.Count < PageSize)
            {
                return kept;
            }

            after = keyOf(page[^1]);
        }
    }

    private async Task<List<AuditedAssessment>> ReadAssessmentsAsync(
        IQueryable<RiskAssessment> assessments, Guid[] assessmentsLeftOut, Guid[] runsLeftOut, CancellationToken cancellationToken)
    {
        var kept = new List<AuditedAssessment>();
        var after = Guid.Empty;
        while (true)
        {
            var page = await assessments
                .Where(item => item.Id > after && !assessmentsLeftOut.Contains(item.Id))
                .OrderBy(item => item.Id).Take(PageSize).ToListAsync(cancellationToken);
            var ids = page.Select(item => item.ScreeningRunId).Except(runsLeftOut).ToArray();
            var runs = await database.ScreeningRuns.AsNoTracking()
                .Where(run => ids.Contains(run.Id)).ToDictionaryAsync(run => run.Id, cancellationToken);
            kept.AddRange(page.Select(item => AuditedAssessment.From(runs.GetValueOrDefault(item.ScreeningRunId), item)));
            if (page.Count < PageSize)
            {
                return kept;
            }

            after = page[^1].Id;
        }
    }

    /// <summary>
    /// The rows of an aggregate with a value outside its closed list or a time that .NET cannot hold. The columns come from the
    /// model, so a new one cannot be forgotten.
    /// </summary>
    private async Task<List<Found>> FindUnreadableAsync(
        IEntityType root, Guid[]? subjects, CancellationToken cancellationToken)
    {
        var found = new List<Found>();
        var lists = new List<object>();
        var tables = root.Model.GetEntityTypes()
            .Where(type => RootOf(type) == root)
            .GroupBy(type => type.GetTableName()!, StringComparer.Ordinal);
        foreach (var table in tables)
        {
            lists.Clear();
            var conditions = table.SelectMany(type => type.GetProperties())
                .Select(property => (IsNeeded: IsNeeded(root, property), Sql: Unreadable(property)))
                .Where(condition => condition.Sql is not null).ToArray();
            if (conditions.Length == 0)
            {
                continue;
            }

            var type = table.First();
            var key = (type == root || type.GetTableName() == root.GetTableName()
                ? root.FindPrimaryKey()!.Properties[0]
                : type.FindOwnership()!.Properties[0]).GetColumnName();
            // Every name comes from the model, and the values of the closed lists are parameters.
            var needed = string.Join(" OR ", conditions.Where(condition => condition.IsNeeded).Select(condition => condition.Sql).DefaultIfEmpty("false"));
            var any = string.Join(" OR ", conditions.Select(condition => condition.Sql));
            var rows = string.Empty;
            if (subjects is not null)
            {
                lists.Add(subjects);
                var owner = root.ClrType == typeof(CustomerFile) ? "id" : root.ClrType == typeof(AuditEntry) ? "entity_id" : "customer_file_id";
                rows = $" AND \"{key}\" IN (SELECT \"{root.FindPrimaryKey()!.Properties[0].GetColumnName()}\" FROM \"{root.GetTableName()}\" "
                    + $"WHERE {owner} = ANY ({{{lists.Count - 1}}}))";
            }

            var sql = $"SELECT \"{key}\"::text AS key, bool_or({needed}) AS is_needed FROM \"{table.Key}\" WHERE ({any}){rows} GROUP BY \"{key}\"";
            found.AddRange(await database.Database.SqlQueryRaw<Found>(sql, [.. lists]).ToListAsync(cancellationToken));
        }

        return [.. found.GroupBy(item => item.Key, StringComparer.Ordinal).Select(group => new Found(group.Key, group.Any(item => item.IsNeeded)))];

        string? Unreadable(IProperty property)
        {
            var column = $"\"{property.GetColumnName()}\"";
            if (property.GetElementType() is { } element)
            {
                return ClosedList(element.ClrType) is { } values ? $"NOT COALESCE({column} <@ {Parameter(values)}, true)" : null;
            }

            var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
            return ClosedList(type) is { } known ? $"NOT COALESCE({column} = ANY ({Parameter(known)}), true)"
                : type == typeof(DateTimeOffset) || type == typeof(DateOnly)
                    ? $"NOT COALESCE({column} BETWEEN '0001-01-02' AND '9999-12-30', true)"
                    : null;
        }

        string Parameter(string[] values)
        {
            lists.Add(values);
            return $"{{{lists.Count - 1}}}";
        }
    }

    private static IEntityType RootOf(IEntityType type) =>
        type.FindOwnership() is { } ownership ? RootOf(ownership.PrincipalEntityType) : type;

    private static string[]? ClosedList(Type type) =>
        type.IsEnum ? Enum.GetNames(type) : type == typeof(Country) ? [.. Country.Codes] : null;

    private static bool IsNeeded(IEntityType root, IProperty property) =>
        // The action is read as text, so its entry stays in the chain.
        root.ClrType == typeof(AuditEntry) ? property.Name != nameof(AuditEntry.Action)
            : root.ClrType == typeof(CustomerFile) ? property.DeclaringType == root && _neededOfFiles.Contains(property.Name)
            : root.ClrType != typeof(ScreeningListVersion);

    private sealed record Found(string Key, bool IsNeeded);

    private sealed record Owned(Guid Id, Guid FileId);
}
