using VeriTier.Domain.RiskScoring;

namespace VeriTier.Application.RiskScoring;

/// <summary>The current policy, factor by factor.</summary>
public sealed class GetRiskPolicy
{
#pragma warning disable CA1822 // Stateless, but endpoints get every use case from the container.
    public RiskPolicyDetails Execute() => new(
#pragma warning restore CA1822
        RiskPolicy.Version,
        [.. RiskPolicy.Factors.Select(factor => new PolicyFactorItem(factor.Factor.ToString(), factor.Values))],
        [.. RiskPolicy.Tiers.Select(tier => new PolicyTierItem(tier.Tier.ToString(), tier.FromPoints, tier.ReviewEveryMonths))],
        [.. RiskPolicy.Rules.Select(rule => new PolicyRuleItem(rule.Rule.ToString(), rule.LowestTier.ToString()))],
        [.. RiskPolicy.Countries.Select(country => new PolicyCountryItem(country.Code, country.Risk.ToString()))]);
}

/// <param name="Countries">The ones that are not standard.</param>
public sealed record RiskPolicyDetails(
    int Version,
    IReadOnlyList<PolicyFactorItem> Factors,
    IReadOnlyList<PolicyTierItem> Tiers,
    IReadOnlyList<PolicyRuleItem> Rules,
    IReadOnlyList<PolicyCountryItem> Countries);

public sealed record PolicyFactorItem(string Factor, IReadOnlyList<PolicyValue> Values);

public sealed record PolicyTierItem(string Tier, int FromPoints, int ReviewEveryMonths);

public sealed record PolicyRuleItem(string Rule, string LowestTier);

public sealed record PolicyCountryItem(string Code, string Risk);
