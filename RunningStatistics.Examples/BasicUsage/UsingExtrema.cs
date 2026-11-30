namespace RunningStatistics.Examples.BasicUsage;

/// <summary>
/// Shows the Extrema statistic: the minimum, the maximum, the range, the counts that tie at each
/// extreme, the readouts of an empty statistic, and merge.
/// </summary>
public static class UsingExtrema
{
    /// <summary>
    /// Fits three values and reads the minimum, the maximum, and the range.
    /// </summary>
    public static void MinMaxRangeExample()
    {
        var extrema = new Extrema();
        extrema.Fit(5.0);
        extrema.Fit(2.0);
        extrema.Fit(9.0);

        // Fit keeps the smallest and the largest observation. Range subtracts the two, so the
        // range here is 7.
        var min = extrema.Min;
        var max = extrema.Max;
        var range = extrema.Range;
    }

    /// <summary>
    /// Shows the tie counts at both extremes.
    /// </summary>
    public static void CountTiesExample()
    {
        // MinCount and MaxCount record how often an extreme appears. A tie at the current
        // minimum raises MinCount, and a new extreme resets that side's count while the other
        // side's count stays. For this data the minimum 2 appears twice and the maximum 9
        // appears twice.
        var extrema = new Extrema();
        extrema.Fit(5.0);
        extrema.Fit(2.0);
        extrema.Fit(2.0);
        extrema.Fit(9.0);
        extrema.Fit(9.0);

        var minCount = extrema.MinCount;
        var maxCount = extrema.MaxCount;
    }

    /// <summary>
    /// Reads an empty statistic.
    /// </summary>
    public static void EmptyExample()
    {
        // This example fits nothing, so no observation exists to report. Min and Max hand
        // back NaN. Range subtracts those NaN readouts, so it stays NaN too. The two counts
        // read back zero.
        var extrema = new Extrema();
        var min = extrema.Min;
        var max = extrema.Max;
        var range = extrema.Range;
        var minCount = extrema.MinCount;
    }

    /// <summary>
    /// Merges two statistics that saw the same minimum.
    /// </summary>
    public static void MergeExample()
    {
        var first = new Extrema();
        first.Fit(3.0);
        first.Fit(7.0);

        var second = new Extrema();
        second.Fit(3.0);
        second.Fit(5.0);

        // Merge takes the deeper extreme from either side. When both sides saw the same
        // minimum, the merge adds the two counts, because the ties on both sides belong to
        // one value. The merged minimum is 3 and its count is 2.
        first.Merge(second);
        var min = first.Min;
        var minCount = first.MinCount;
        var max = first.Max;
        var maxCount = first.MaxCount;
    }
}
