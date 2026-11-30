namespace RunningStatistics.Examples.BasicUsage;

/// <summary>
/// Shows how to fit observations to the running mean and read its state. Covers single fits,
/// the weighted count overload, the batch fit, merge, and the state a reset leaves behind.
/// </summary>
public static class UsingMean
{
    /// <summary>
    /// Fits three doubles one at a time and reads the count and the average.
    /// </summary>
    public static void FitOneAtATimeExample()
    {
        var mean = new Mean();

        // Fit takes one finite double. NaN or infinity throws an ArgumentException, so the
        // statistic never stores an undefined observation.
        mean.Fit(2.0);
        mean.Fit(4.0);
        mean.Fit(6.0);

        var nobs = mean.Nobs;
        var average = mean.Value;
    }

    /// <summary>
    /// Fits one value many times through the count overload and compares it with single fits.
    /// </summary>
    public static void WeightedFitExample()
    {
        var weighted = new Mean();
        weighted.Fit(5.0, 3);

        // The count overload adds one value many times in a single step. The state then matches
        // three single fits of the same value: both routes reach the count 3 and the average 5.
        var replay = new Mean();
        replay.Fit(5.0);
        replay.Fit(5.0);
        replay.Fit(5.0);
        var weightedNobs = weighted.Nobs;
        var replayNobs = replay.Nobs;
        var weightedAverage = weighted.Value;
        var replayAverage = replay.Value;

        // A count of zero changes nothing, so a fresh statistic keeps its undefined average.
        var untouched = new Mean();
        untouched.Fit(7.0, 0);
        var untouchedNobs = untouched.Nobs;
    }

    /// <summary>
    /// Fits a whole collection in one call.
    /// </summary>
    public static void BatchFitExample()
    {
        var mean = new Mean();
        mean.Fit(new List<double> { 5.0, 10.0, 15.0 });

        // The batch route folds the collection in one pass, with no copy, so an iterable that
        // hands out each value only once still works. The route checks every value before it
        // updates the state, so a rejected value leaves the statistic exactly as it was.
        var nobs = mean.Nobs;
        var average = mean.Value;
    }

    /// <summary>
    /// Joins two partly filled means with Merge.
    /// </summary>
    public static void MergeExample()
    {
        var first = new Mean();
        first.Fit(2.0);

        var second = new Mean();
        second.Fit(8.0, 3);

        // Merge weights the other average by its count over the combined count, so every
        // observation on both sides carries equal weight in the result. The merged state holds
        // four observations and the average 5.
        first.Merge(second);
        var mergedNobs = first.Nobs;
        var mergedAverage = first.Value;
    }

    /// <summary>
    /// Reads an empty statistic and shows what a reset leaves behind.
    /// </summary>
    public static void ResetAndEmptyExample()
    {
        var mean = new Mean();

        // With zero observations the average is undefined, so Value hands back NaN. The stored
        // total stays zero, but the readout guards on the count and reports no average.
        var emptyAverage = mean.Value;

        mean.Fit(9.0);
        mean.Reset();

        // A reset clears the count and the stored total. The statistic then reads like a fresh
        // one: the count is 0 and the average is NaN again.
        var nobsAfterReset = mean.Nobs;
        var averageAfterReset = mean.Value;
    }
}
