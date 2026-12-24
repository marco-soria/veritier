using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VeriTier.Adapters.DemoData;
using VeriTier.Api.Security;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.Screening;
using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.DemoData;

public sealed class DemoCustomersTests : IAsyncLifetime
{
    // Production is seeded once with these customers. A change here makes a second run there add or refuse files.
    private const string CustomersHash = "b5d8c926a50e278638c34b6d80afa30279bed7c70084f59d5998d4c46aa18453";

    private IReadOnlyList<ScreeningEntryItem> _entries = null!;
    private IReadOnlyList<DemoCustomer> _customers = null!;

    public async ValueTask InitializeAsync()
    {
        _entries = await DemoList.EntriesAsync();
        _customers = DemoCustomers.Create(_entries);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public void Create_SameEntries_AlwaysGivesTheSameCustomers()
    {
        var text = JsonSerializer.Serialize(_customers);

        Assert.Equal(text, JsonSerializer.Serialize(DemoCustomers.Create(_entries)));
        Assert.Equal(CustomersHash, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
    }

    [Fact]
    public void Create_OtherEntries_ChangesOnlyThePlantedCustomers()
    {
        var others = DemoCustomers.Create([.. _entries.Reverse()]);

        Assert.All(_customers.Zip(others).Where(pair => pair.First.PlantedReference is null), pair =>
            Assert.Equal(JsonSerializer.Serialize(pair.First), JsonSerializer.Serialize(pair.Second)));
    }

    [Fact]
    public void Create_TooFewEntries_Throws() =>
        Assert.Throws<InvalidOperationException>(() => DemoCustomers.Create([.. _entries.Take(5)]));

    [Fact]
    public void Create_Groups_HaveTheirSizesAndUniqueNumbers()
    {
        Assert.Equal(
            [(DemoGroup.Draft, 20), (DemoGroup.Clean, 130), (DemoGroup.PlantedSamePerson, 24), (DemoGroup.PlantedOnlyTheName, 16),
                (DemoGroup.DeclaredPep, 6), (DemoGroup.InventedCountry, 4)],
            _customers.CountBy(customer => customer.Group).OrderBy(group => group.Key).Select(group => (group.Key, group.Value)));
        Assert.Equal(Enumerable.Range(1, 200), _customers.Select(customer => customer.Position));
        Assert.Equal(200, _customers.Select(customer => customer.Input.DocumentNumber).Distinct().Count());
        Assert.All(_customers, customer => Assert.StartsWith("DEMO", customer.Input.DocumentNumber, StringComparison.Ordinal));
        foreach (var group in new[] { DemoGroup.PlantedSamePerson, DemoGroup.PlantedOnlyTheName })
        {
            var kinds = _customers.Where(customer => customer.Group == group).CountBy(customer => customer.PlantedReference![..3]);
            Assert.Single(kinds.Select(kind => kind.Value).Distinct());
        }

        Assert.Equal(40, _customers.Select(customer => customer.PlantedReference).OfType<string>().Distinct().Count());
        // The newest page of the list shows more than one group.
        Assert.True(_customers.TakeLast(50).Select(customer => customer.Group).Distinct().Count() >= 4);
    }

    [Fact]
    public void Create_EveryInput_IsValidLikeTheForm() =>
        Assert.All(_customers, customer => Assert.Null(ValidatedInput.From(customer.Input, DemoList.Now).Failure));

    [Fact]
    public void Create_EveryAge_FitsTheOccupationAllThrough2026() =>
        Assert.All(_customers, customer =>
        {
            var born = DateOnly.ParseExact(customer.Input.DateOfBirth!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var (youngest, oldest) = customer.Input.Occupation switch
            {
                nameof(Occupation.Student) => (18, 30),
                nameof(Occupation.Retired) => (62, 120),
                _ => (22, 67),
            };
            Assert.True(born.AddYears(youngest) <= new DateOnly(2026, 1, 1), $"Customer {customer.Position} is too young.");
            Assert.True(born.AddYears(oldest + 1) > new DateOnly(2026, 12, 31), $"Customer {customer.Position} is too old.");
        });

    [Fact]
    public void Create_PlantedDatesOfBirth_AreTheEntrysOnlyForTheSamePerson()
    {
        var byReference = _entries.ToDictionary(entry => entry.Reference);
        Assert.All(_customers.Where(customer => customer.PlantedReference is not null), customer => Assert.Equal(
            customer.Group == DemoGroup.PlantedSamePerson,
            customer.Input.DateOfBirth == byReference[customer.PlantedReference!].DateOfBirth?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Create_CleanGroup_CoversTheClosedListsAndEveryTierByPoints()
    {
        var clean = _customers.Where(customer => customer.Group == DemoGroup.Clean).ToArray();

        Assert.Equal(Enum.GetNames<Occupation>().Order(), clean.Select(customer => customer.Input.Occupation!).Distinct().Order());
        Assert.Equal(
            Enum.GetNames<MonthlyVolume>().Order(), clean.Select(customer => customer.Input.ExpectedMonthlyVolumeUsd!).Distinct().Order());
        Assert.Equal(Enum.GetNames<SourceOfFunds>().Order(), clean.Select(customer => customer.Input.SourceOfFunds!).Distinct().Order());
        Assert.True(clean.Select(customer => customer.Input.Nationality).Distinct().Count() > 8);
        Assert.All(clean, customer => Assert.False(customer.Input.IsPoliticallyExposed));
    }

    [Fact]
    public async Task Create_Screened_HitsThePlantedEntriesAndReachesEveryTier()
    {
        var list = await DemoList.PublishedAsync();
        var tiers = new HashSet<DueDiligenceTier>();
        foreach (var customer in _customers)
        {
            var (run, assessment) = DemoList.Assess(DemoList.FileOf(customer), list);
            if (customer.Group == DemoGroup.Clean && assessment.Rules.Count == 0)
            {
                tiers.Add(assessment.Tier);
            }

            if (customer.PlantedReference is { } reference)
            {
                var hit = Assert.Single(run.Hits, hit => hit.Reference == reference);
                Assert.Equal(customer.Group == DemoGroup.PlantedSamePerson ? HitStrength.Strong : HitStrength.Weak, hit.Strength);
            }

            if (customer.Group == DemoGroup.DeclaredPep)
            {
                Assert.Equal((0, DueDiligenceTier.Enhanced), (run.Hits.Count, assessment.Tier));
            }
        }

        Assert.Equal(3, tiers.Count);
    }

    /// <summary>What the owner sees after the next edition (brief 15): two files have new hits, and every other one is as it was.</summary>
    [Fact]
    public async Task Compare_WithTheNextEdition_GivesOnlyTheTwoPlantedCustomersAnotherResult()
    {
        var lists = await DemoList.AllPublishedAsync();
        var changed = new List<string>();
        foreach (var customer in _customers)
        {
            var file = DemoList.FileOf(customer);
            var (before, after) = (DemoList.Assess(file, lists[0]).Run, DemoList.Assess(file, lists[1]).Run);
            var old = before.Hits.ToDictionary(hit => hit.Reference, StringComparer.Ordinal);
            var entries = lists[0].Entries.ToDictionary(entry => entry.Reference, StringComparer.Ordinal);
            var now = lists[1].Entries.ToDictionary(entry => entry.Reference, StringComparer.Ordinal);
            var found = after.Hits
                .Select(hit => (hit.Reference, hit.Strength, Novelty: FileComparison.NoveltyOf(
                    entries.GetValueOrDefault(hit.Reference), now[hit.Reference], old.ContainsKey(hit.Reference))))
                .Where(hit => hit.Novelty != HitNovelty.Known)
                .Select(hit => $"{customer.Position} {hit.Reference} {hit.Strength} {hit.Novelty}");
            changed.AddRange(found);
            Assert.Empty(old.Keys.Except(after.Hits.Select(hit => hit.Reference)));
        }

        Assert.Equal(["2 PEP-0081 Weak NewEntry", "12 SAN-0019 Strong ChangedEntry"], changed);
    }

    [Fact]
    public void Create_PlantedNames_DifferFromTheirEntryAsTheirVariationSays()
    {
        var byReference = _entries.ToDictionary(entry => entry.Reference);
        var planted = _customers.Where(customer => customer.PlantedReference is not null).ToArray();
        Assert.All(
            planted.Where(customer => customer.Group == DemoGroup.PlantedSamePerson).CountBy(customer => customer.Variation!.Value),
            variation => Assert.Equal(4, variation.Value));
        Assert.All(planted, customer =>
        {
            var entry = byReference[customer.PlantedReference!];
            var name = $"{customer.Input.GivenName} {customer.Input.FamilyName}";
            var words = name.Split(' ');
            var original = entry.Name.Split(' ');
            switch (customer.Variation)
            {
                case NameVariation.Equal:
                    Assert.Equal(entry.Name, name);
                    break;
                case NameVariation.MissingSurname:
                    Assert.Equal(original[..^1], words);
                    break;
                case NameVariation.OtherOrder:
                    Assert.NotEqual(original, words);
                    Assert.Equal(original.Order(StringComparer.Ordinal), words.Order(StringComparer.Ordinal));
                    break;
                case NameVariation.Typo:
                    Assert.Equal(original[1..], words[1..]);
                    Assert.Equal(2, original[0].Zip(words[0]).Count(pair => pair.First != pair.Second));
                    break;
                case NameVariation.NoAccents:
                    Assert.NotEqual(entry.Name, name);
                    Assert.True(name.All(char.IsAscii));
                    Assert.Equal(entry.Name.Length, name.Length);
                    break;
                case NameVariation.OtherName:
                    Assert.NotEqual(entry.Name, name);
                    Assert.Contains(name, entry.OtherNames);
                    break;
                default:
                    Assert.Fail("A planted customer has a variation.");
                    break;
            }
        });
    }

    [Fact]
    public void DemoUsers_AreTwoAnalysts_WhoAreNotDevelopmentIdentities()
    {
        Assert.NotEqual(DemoUsers.Creator.UserId, DemoUsers.Submitter.UserId);
        Assert.Equal(5, DevelopmentTokenIssuer.UserIds.Distinct().Count());
        foreach (var user in new[] { DemoUsers.Creator, DemoUsers.Submitter })
        {
            Assert.Equal([Role.Analyst], user.Roles);
            Assert.DoesNotContain(user.UserId, DevelopmentTokenIssuer.UserIds);
        }
    }
}
