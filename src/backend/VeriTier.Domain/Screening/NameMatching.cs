namespace VeriTier.Domain.Screening;

/// <summary>The higher of two scores decides. Both are kept, so that a result can be explained (ADR-0012).</summary>
public readonly record struct NameScore(decimal SortedText, decimal TokenAlignment)
{
    public decimal Value => Math.Max(SortedText, TokenAlignment);
}

/// <summary>Compares two full names. The result does not depend on which one is first or on the order of their parts.</summary>
public static class NameMatching
{
    /// <summary>
    /// Goes up with every change that can change a score, or which name of an entry is kept. A screening run stores it. Version 2
    /// prefers the equal name between names with one score.
    /// </summary>
    public const int RuleVersion = 2;

    /// <summary>A pair of tokens below it means that a part of the name is missing.</summary>
    public const decimal MinimumPair = 0.80m;

    public static NameScore Compare(NormalizedName one, NormalizedName other)
    {
        ArgumentNullException.ThrowIfNull(one);
        ArgumentNullException.ThrowIfNull(other);
        return new NameScore(Round(JaroWinkler.Similarity(one.SortedText, other.SortedText)), Align(one, other));
    }

    private static decimal Align(NormalizedName one, NormalizedName other)
    {
        var (shorter, longer) = IsShorter(one, other) ? (one, other) : (other, one);
        if (shorter.Tokens.Count < 2)
        {
            return 0;
        }

        var pairs = new List<(decimal Score, int Shorter, int Longer)>(shorter.Tokens.Count * longer.Tokens.Count);
        for (var index = 0; index < shorter.Tokens.Count; index++)
        {
            for (var candidate = 0; candidate < longer.Tokens.Count; candidate++)
            {
                var score = Round(JaroWinkler.Similarity(shorter.Tokens[index], longer.Tokens[candidate]));
                if (score >= MinimumPair)
                {
                    pairs.Add((score, index, candidate));
                }
            }
        }

        // Best pair first, then by position. Trying every pairing would explode with a long name.
        pairs.Sort((left, right) =>
            (right.Score, left.Shorter, left.Longer).CompareTo((left.Score, right.Shorter, right.Longer)));
        var usedInShorter = new bool[shorter.Tokens.Count];
        var usedInLonger = new bool[longer.Tokens.Count];
        var paired = 0;
        var sum = 0m;
        foreach (var (score, index, candidate) in pairs)
        {
            if (usedInShorter[index] || usedInLonger[candidate])
            {
                continue;
            }

            usedInShorter[index] = usedInLonger[candidate] = true;
            paired++;
            sum += score * shorter.Tokens[index].Length;
        }

        return paired == shorter.Tokens.Count ? Round(sum / shorter.Letters) : 0;
    }

    private static bool IsShorter(NormalizedName one, NormalizedName other) =>
        (one.Tokens.Count, one.Letters, string.CompareOrdinal(one.SortedText, other.SortedText))
            .CompareTo((other.Tokens.Count, other.Letters, 0)) <= 0;

    // Rounded before it is compared, so the number shown is the number that decided.
    private static decimal Round(double value) => Round((decimal)value);

    private static decimal Round(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
