using System.Globalization;
using VeriTier.Application.Cases;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.RiskScoring;
using VeriTier.Application.Screening;
using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.DemoData;

/// <summary>The use cases of one unit of work.</summary>
public sealed class DemoUseCases(
    ListScreeningLists lists,
    ListScreeningEntries entries,
    FindCustomerFileByDocument find,
    CreateCustomerFile create,
    GetCustomerFile get,
    SubmitCustomerFile submit,
    GetAssessment assessment,
    GetCaseOfCustomerFile reviewCase)
{
    public ListScreeningLists Lists { get; } = lists;

    public ListScreeningEntries Entries { get; } = entries;

    public FindCustomerFileByDocument Find { get; } = find;

    public CreateCustomerFile Create { get; } = create;

    public GetCustomerFile Get { get; } = get;

    public SubmitCustomerFile Submit { get; } = submit;

    public GetAssessment Assessment { get; } = assessment;

    public GetCaseOfCustomerFile ReviewCase { get; } = reviewCase;
}

/// <summary>Runs work with use cases of their own, as a request has.</summary>
public delegate Task InDemoScope(Func<DemoUseCases, Task> work);

/// <summary>
/// Creates the demo customers through the use cases, as a person would (ADR-0015). What exists is skipped, so a second run
/// adds nothing and one that was interrupted is completed. The output has counts, file ids and list references only.
/// </summary>
public sealed class DemoDataSeeder(InDemoScope inScope, TimeProvider clock, TextWriter output)
{
    private readonly Dictionary<string, int> _tiers = [];
    private readonly List<string> _leftAlone = [];
    private readonly List<string> _refused = [];
    private readonly List<string> _missedHits = [];
    private bool _isPlannedFromActive;
    private int _existing;
    private int _created;
    private int _submitted;
    private int _cases;
    private int _plantedHits;
    private int _unplannedHits;
    private int _otherHitsOfPlanted;

    /// <returns>True when everything that was planned exists. A dry run is true when nothing stands in the way.</returns>
    public async Task<bool> RunAsync(bool dryRun, CancellationToken cancellationToken)
    {
        var started = clock.GetTimestamp();
        ScreeningListSummary? list = null;
        ScreeningListSummary? active = null;
        List<ScreeningEntryItem> entries = [];
        await inScope(async useCases =>
        {
            // Newest first, and the newest is the active one. The plan depends on every entry, so it comes from the oldest version:
            // a run after another publication must find the same customers (ADR-0015).
            var lists = await useCases.Lists.ExecuteAsync(cancellationToken);
            if (lists.Count == 0)
            {
                return;
            }

            (active, list) = (lists[0], lists[^1]);
            string? after = null;
            do
            {
                var page = (await useCases.Entries.ExecuteAsync(list.Id, after, cancellationToken)).Value;
                entries.AddRange(page.Items);
                after = page.Next;
            }
            while (after is not null);
        });
        if (list is null || active is null)
        {
            await output.WriteLineAsync("Refused: no screening list is published. An Admin publishes one on the page \"Screening lists\".");
            return false;
        }

        _isPlannedFromActive = list.Id == active.Id;
        var customers = DemoCustomers.Create(entries);
        await output.WriteLineAsync(
            $"{(dryRun ? "Dry run: nothing is written. " : string.Empty)}Screening list version {list.Number}, edition {list.Edition}.");
        if (!_isPlannedFromActive)
        {
            await output.WriteLineAsync($"The active list is version {active.Number}, edition {active.Edition}. The plan is of the oldest one.");
        }

        await output.WriteLineAsync($"Planned: {customers.Count} files, {customers.Count(customer => customer.IsSubmitted)} of them submitted");
        foreach (var group in customers.CountBy(customer => customer.Group).OrderBy(group => group.Key))
        {
            await output.WriteLineAsync($"  {group.Key}: {group.Value}");
        }

        foreach (var customer in customers)
        {
            await inScope(useCases => PrepareAsync(useCases, customer, dryRun, cancellationToken));
        }

        await WriteResultAsync(dryRun, customers.Count(customer => customer.PlantedReference is not null));
        await output.WriteLineAsync($"Time: {clock.GetElapsedTime(started).TotalSeconds:0.0} s");
        var isComplete = _leftAlone.Count == 0 && _refused.Count == 0;
        await output.WriteLineAsync($"Result: {(isComplete ? dryRun ? "ready" : "complete" : "INCOMPLETE")}");
        return isComplete;
    }

    private async Task PrepareAsync(
        DemoUseCases useCases, DemoCustomer customer, bool dryRun, CancellationToken cancellationToken)
    {
        var found = await useCases.Find.ExecuteAsync(customer.Input, cancellationToken);
        if (IsRefused(customer, found))
        {
            return;
        }

        CustomerFileDetails? file = null;
        if (found.Value is { } id)
        {
            file = (await useCases.Get.ExecuteAsync(id, cancellationToken)).Value;
            _existing++;
            if (IsDraft(file) && !IsUntouched(file, customer.Input) && (customer.IsSubmitted || file.Version == 1))
            {
                _leftAlone.Add($"file {id}");
                return;
            }
        }
        else if (dryRun)
        {
            _created++;
        }
        else
        {
            var created = await useCases.Create.ExecuteAsync(DemoUsers.Creator, customer.Input, cancellationToken);
            if (IsRefused(customer, created))
            {
                return;
            }

            file = created.Value;
            _created++;
        }

        if (!customer.IsSubmitted)
        {
            return;
        }

        if (file is null || IsDraft(file))
        {
            if (!dryRun && IsRefused(customer, await useCases.Submit.ExecuteAsync(
                DemoUsers.Submitter, file!.Id, file.Version, cancellationToken)))
            {
                return;
            }

            _submitted++;
        }

        if (!dryRun)
        {
            Count(customer, file!.Id, (await useCases.Assessment.ExecuteAsync(file.Id, cancellationToken)).Value);
            // The only failure is that the file has no case.
            _cases += (await useCases.ReviewCase.ExecuteAsync(file.Id, cancellationToken)).Failure is null ? 1 : 0;
        }
    }

    private void Count(DemoCustomer customer, Guid fileId, AssessmentDetails assessment)
    {
        _tiers[assessment.Tier] = _tiers.GetValueOrDefault(assessment.Tier) + 1;
        // A later edition can know more about an entry, which makes a weak hit a strong one.
        string[] strengths = customer.Group == DemoGroup.PlantedSamePerson ? [nameof(HitStrength.Strong)]
            : _isPlannedFromActive ? [nameof(HitStrength.Weak)]
            : [nameof(HitStrength.Weak), nameof(HitStrength.Strong)];
        if (customer.PlantedReference is { } planted)
        {
            if (assessment.Run.Hits.Any(hit => hit.Reference == planted && strengths.Contains(hit.Strength)))
            {
                _plantedHits++;
            }
            else
            {
                _missedHits.Add($"{planted} by file {fileId} ({customer.Variation})");
            }
        }

        var unplanned = assessment.Run.Hits.Count(hit => hit.Reference != customer.PlantedReference);
        if (customer.PlantedReference is null)
        {
            _unplannedHits += unplanned;
        }
        else
        {
            _otherHitsOfPlanted += unplanned;
        }
    }

    private async Task WriteResultAsync(bool dryRun, int planted)
    {
        await output.WriteLineAsync($"Skipped, already there: {_existing}");
        await output.WriteLineAsync($"{(dryRun ? "To create" : "Created")}: {_created}");
        await output.WriteLineAsync($"{(dryRun ? "To submit" : "Submitted")}: {_submitted}");
        if (dryRun)
        {
            await output.WriteLineAsync("Tiers, cases and hits: known after a real run");
        }
        else
        {
            await output.WriteLineAsync("Tiers: " + string.Join(", ", Enum.GetNames<DueDiligenceTier>().Select(tier => $"{tier} {_tiers.GetValueOrDefault(tier)}")));
            await output.WriteLineAsync($"Files with a case: {_cases}");
            await output.WriteLineAsync($"Planted hits found: {_plantedHits} of {planted}");
            await WriteAllAsync("Planted hit missed", _missedHits);
            await output.WriteLineAsync($"Unplanned hits: {_unplannedHits}; planted files that also hit another entry: {_otherHitsOfPlanted}");
        }

        await WriteAllAsync("Left alone, a draft that is not as it was seeded", _leftAlone);
        await WriteAllAsync("Refused", _refused);
    }

    private async Task WriteAllAsync(string what, IEnumerable<string> references)
    {
        foreach (var reference in references)
        {
            await output.WriteLineAsync($"{what}: {reference}");
        }
    }

    /// <summary>Another process can take a document or edit a draft at any moment. The kind of the failure has no value.</summary>
    private bool IsRefused<T>(DemoCustomer customer, Result<T> result)
    {
        if (result.Failure is null)
        {
            return false;
        }

        _refused.Add($"customer {customer.Position} ({result.Failure.GetType().Name})");
        return true;
    }

    private static bool IsDraft(CustomerFileDetails file) => file.Status == nameof(CustomerFileStatus.Draft);

    /// <summary>
    /// Nothing says who created a file. A draft in its first version that equals the plan in every field was seeded; any
    /// other one belongs to somebody.
    /// </summary>
    private static bool IsUntouched(CustomerFileDetails file, CustomerFileInput input) =>
        file.Version == 1
        && file.GivenName == input.GivenName
        && file.FamilyName == input.FamilyName
        && file.DateOfBirth?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == input.DateOfBirth
        && file.Nationality == input.Nationality
        && file.CountryOfResidence == input.CountryOfResidence
        && file.DocumentType == input.DocumentType
        && file.DocumentIssuingCountry == input.DocumentIssuingCountry
        && file.Occupation == input.Occupation
        && file.ExpectedMonthlyVolumeUsd == input.ExpectedMonthlyVolumeUsd
        && file.SourceOfFunds == input.SourceOfFunds
        && file.IsPoliticallyExposed == input.IsPoliticallyExposed;
}
