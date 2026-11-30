namespace RunningStatistics.Examples.BasicUsage;

/// <summary>
/// Shows the CountMap statistic. Counts categories with a CountMap of strings: the count of
/// one key, the unique and total counts, the keys and the values, and iteration over the
/// pairs. Then reads an int-keyed map ordered by its keys: Mode, Median, Quantile, MinKey,
/// and MaxKey.
/// </summary>
public static class UsingCountMap
{
    /// <summary>
    /// Counts string categories and reads the map itself.
    /// </summary>
    public static void CategoryCountsExample()
    {
        var categories = new CountMap<string>();
        categories.Fit("apple");
        categories.Fit("apple");
        categories.Fit("pear", 3);
        categories.Fit("plum", 7);

        // The map answers the count of one key directly. It reads zero for a key that it
        // never fitted, so a missing category costs no lookup error. That read does not
        // add the key to the map either.
        var appleCount = categories["apple"];
        var missingCount = categories["kiwi"];

        // Count answers how many unique keys the map holds. UniqueObs repeats that number
        // as a long, so it lines up with Nobs, which counts every fitted observation.
        var uniqueKeys = categories.Count;
        var uniqueObs = categories.UniqueObs;
        var totalObs = categories.Nobs;

        // Keys and Values hand out the two halves of the map in one stored order, so a
        // caller can read one half alone.
        var keys = categories.Keys;
        var values = categories.Values;

        // The map iterates over key-and-count pairs directly, so one loop reads both
        // halves of every entry.
        foreach (var (key, count) in categories)
        {
            var pairKey = key;
            var pairCount = count;
        }
    }

    /// <summary>
    /// Reads the ordered readouts of an int-keyed map: the mode, the extremes, and the
    /// quantiles of the fitted counts.
    /// </summary>
    public static void OrderedNumericKeysExample()
    {
        var votes = new CountMap<int>();
        votes.Fit(1, 5);
        votes.Fit(2, 9);
        votes.Fit(3, 2);

        // Mode answers the key with the highest count, so the key 2 with nine fitted
        // observations answers here. MinKey and MaxKey answer the smallest and the largest
        // fitted key, ordered by the map's comparer.
        var mode = votes.Mode;
        var minKey = votes.MinKey;
        var maxKey = votes.MaxKey;

        // Median is Quantile(0.5). The quantile walks the keys in order and adds up their
        // counts, then answers the first key at which the running share reaches the
        // probability. These ordered readouts throw on an empty map, because no key can
        // answer in place of a number.
        var median = votes.Median;
        var ninetiethPercent = votes.Quantile(0.9);
    }
}
