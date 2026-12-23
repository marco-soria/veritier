using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.Domain.RiskScoring;

// Classes, not records: a record's ToString() prints every member, and these describe a person.

/// <summary>A field of the customer file that holds a country.</summary>
public enum CountryField
{
    Nationality,
    CountryOfResidence,
    DocumentIssuingCountry,
}

/// <summary>
/// The points and the tier of one file after one screening run, with all that explains them (ADR-0013). It never changes
/// and is not computed again when it is shown.
/// </summary>
public sealed class RiskAssessment
{
    private readonly List<RiskContribution> _contributions = [];

    private RiskAssessment()
    {
    }

    public Guid Id { get; private init; }

    public Guid CustomerFileId { get; private init; }

    public Guid ScreeningRunId { get; private init; }

    public int PolicyVersion { get; private init; }

    public int Points { get; private init; }

    public DueDiligenceTier Tier { get; private init; }

    /// <summary>Every rule that applied, also when the points alone give the same tier.</summary>
    public IReadOnlyList<TierRule> Rules { get; private init; } = null!;

    public DateTimeOffset AssessedAt { get; private init; }

    /// <summary>One for each factor of the policy, zeros included. In the order of <see cref="RiskContribution.Position"/>.</summary>
    public IReadOnlyCollection<RiskContribution> Contributions => _contributions;

    /// <exception cref="InvalidOperationException">The run belongs to another file.</exception>
    public static RiskAssessment Assess(Guid id, CustomerFile file, ScreeningRun run, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(run);
        if (run.CustomerFileId != file.Id)
        {
            throw new InvalidOperationException("The screening run belongs to another customer file.");
        }

        var (person, risk) = (file.Person, file.Risk);
        (CountryField Field, CountryRisk Risk)[] countries =
        [
            (CountryField.Nationality, RiskPolicy.RiskOf(person.Nationality)),
            (CountryField.CountryOfResidence, RiskPolicy.RiskOf(person.CountryOfResidence)),
            (CountryField.DocumentIssuingCountry, RiskPolicy.RiskOf(file.Document.IssuingCountry)),
        ];
        var countryRisk = countries.Max(country => country.Risk);
        CountryField[] causes = countryRisk == CountryRisk.Standard
            ? []
            : [.. countries.Where(country => country.Risk == countryRisk).Select(country => country.Field)];
        var hasStrongHit = run.Hits.Any(hit => hit.Strength == HitStrength.Strong);
        var hasWeakHit = run.Hits.Any(hit => hit.Strength == HitStrength.Weak);

        // Each value with the factor it belongs to, in the order of the policy.
        (RiskFactor Factor, Enum Value, CountryField[] Causes)[] values =
        [
            (RiskFactor.Occupation, risk.Occupation, []),
            (RiskFactor.ExpectedMonthlyVolume, risk.ExpectedMonthlyVolume, []),
            (RiskFactor.SourceOfFunds, risk.SourceOfFunds, []),
            (RiskFactor.VolumeDoesNotFitOccupation,
                Answer(!RiskPolicy.FitsOccupation(risk.ExpectedMonthlyVolume, risk.Occupation)), []),
            (RiskFactor.CountryRisk, countryRisk, causes),
            (RiskFactor.LivesOutsideNationality, Answer(person.CountryOfResidence.Code != person.Nationality.Code), []),
            (RiskFactor.PoliticallyExposed, Answer(risk.IsPoliticallyExposed), []),
            (RiskFactor.Screening,
                hasStrongHit ? ScreeningOutcome.StrongHit
                    : hasWeakHit ? ScreeningOutcome.OnlyWeakHits
                    : ScreeningOutcome.NoHit,
                []),
        ];
        RiskContribution[] contributions =
        [
            .. values.Select((item, position) => new RiskContribution
            {
                Position = position,
                Factor = item.Factor,
                Value = item.Value.ToString(),
                Causes = item.Causes,
                Points = RiskPolicy.PointsFor(item.Factor, item.Value.ToString()),
            }),
        ];

        (TierRule Rule, bool Applies)[] rules =
        [
            (TierRule.DeclaredPep, risk.IsPoliticallyExposed),
            (TierRule.HighRiskCountry, countryRisk == CountryRisk.High),
            (TierRule.StrongHit, hasStrongHit),
            (TierRule.WeakHit, hasWeakHit),
        ];
        TierRule[] applied = [.. rules.Where(rule => rule.Applies).Select(rule => rule.Rule)];
        var points = contributions.Sum(contribution => contribution.Points);
        var assessment = new RiskAssessment
        {
            Id = id,
            CustomerFileId = file.Id,
            ScreeningRunId = run.Id,
            PolicyVersion = RiskPolicy.Version,
            Points = points,
            Tier = RiskPolicy.TierFor(points, applied),
            Rules = applied,
            AssessedAt = StoredTime.Cut(now),
        };
        assessment._contributions.AddRange(contributions);
        return assessment;
    }

    private static YesOrNo Answer(bool value) => value ? YesOrNo.Yes : YesOrNo.No;
}

/// <summary>What one factor added. It never holds a country, only its risk and the fields that caused it.</summary>
public sealed class RiskContribution
{
    /// <summary>Starts at 0.</summary>
    public required int Position { get; init; }

    public required RiskFactor Factor { get; init; }

    /// <summary>One of the values that the policy lists for the factor.</summary>
    public required string Value { get; init; }

    /// <summary>The fields with this country risk. Empty for the other factors and for a standard risk.</summary>
    public required IReadOnlyList<CountryField> Causes { get; init; }

    public required int Points { get; init; }
}
