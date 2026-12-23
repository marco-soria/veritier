namespace VeriTier.Domain.Screening;

/// <summary>Similarity of two texts, from 0 to 1 (ADR-0012).</summary>
public static class JaroWinkler
{
    private const double PrefixWeight = 0.1;
    private const int MaxPrefix = 4;
    private const double PrefixFrom = 0.7;

    /// <summary>The same in both directions. An empty text is like nothing, not even another empty one.</summary>
    public static double Similarity(string one, string other)
    {
        ArgumentNullException.ThrowIfNull(one);
        ArgumentNullException.ThrowIfNull(other);
        if (one.Length == 0 || other.Length == 0)
        {
            return 0;
        }

        // Matching goes from left to right through the first text, so a fixed order gives one result per pair.
        var order = one.Length.CompareTo(other.Length);
        var (first, second) = order < 0 || (order == 0 && string.CompareOrdinal(one, other) <= 0) ? (one, other) : (other, one);
        var jaro = Jaro(first, second);
        if (jaro <= PrefixFrom)
        {
            return jaro;
        }

        var prefix = 0;
        while (prefix < Math.Min(MaxPrefix, first.Length) && first[prefix] == second[prefix])
        {
            prefix++;
        }

        return jaro + (prefix * PrefixWeight * (1 - jaro));
    }

    private static double Jaro(string first, string second)
    {
        var window = Math.Max(0, (second.Length / 2) - 1);
        var inFirst = new bool[first.Length];
        var inSecond = new bool[second.Length];
        var matches = 0;
        for (var index = 0; index < first.Length; index++)
        {
            var end = Math.Min(second.Length, index + window + 1);
            for (var candidate = Math.Max(0, index - window); candidate < end; candidate++)
            {
                if (!inSecond[candidate] && first[index] == second[candidate])
                {
                    inFirst[index] = inSecond[candidate] = true;
                    matches++;
                    break;
                }
            }
        }

        if (matches == 0)
        {
            return 0;
        }

        var outOfOrder = 0;
        var next = 0;
        for (var index = 0; index < first.Length; index++)
        {
            if (!inFirst[index])
            {
                continue;
            }

            while (!inSecond[next])
            {
                next++;
            }

            if (first[index] != second[next])
            {
                outOfOrder++;
            }

            next++;
        }

        // Half of an odd number keeps its fraction; some implementations round it down.
        return (((double)matches / first.Length) + ((double)matches / second.Length)
            + ((matches - (outOfOrder / 2.0)) / matches)) / 3;
    }
}
