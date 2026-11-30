namespace RunningStatistics.Examples.CommonInterface;

/// <summary>
/// Shows the four UncheckedFit twins of the Fit routes. These routes skip validation, so the
/// caller vouches for the data. The hot-loop pattern filters bad values first and then calls
/// the unchecked route. The unchecked batch route writes as it goes, while the checked batch
/// route does not.
/// </summary>
public static class UncheckedFitUsage
{
    /// <summary>
    /// Fits a filtered stream one value at a time in a hot loop.
    /// </summary>
    public static void HotLoopExample()
    {
        // The generator sets its seed in advance with a fixed literal, so the data stays the
        // same on every run. The loop poisons every fiftieth reading with a NaN, which stands
        // in for the corrupt values a real feed sends.
        var rng = new Random(20251129);
        var readings = new List<double>();
        for (var i = 0; i < 500; i++)
        {
            var x = rng.NextDouble() * 10.0 - 5.0;
            if (i % 50 == 0) x = double.NaN;
            readings.Add(x);
        }

        var mean = new Mean();

        // The caller filters bad values before the hot loop runs. Math.Abs(value) <
        // double.PositiveInfinity reads false for NaN and for both infinities, so one test
        // drops all three bad forms at once. The loop then feeds only clean values.
        for (var i = 0; i < readings.Count; i++)
        {
            var value = readings[i];
            if (Math.Abs(value) < double.PositiveInfinity)
            {
                mean.UncheckedFit(value);
            }
        }

        // The unchecked route skips the per-value check, so the loop spends its work on the
        // state update alone. This is the route for a stream so large that validating each
        // value twice would cost too much. Pick it once the caller proved the values safe already.
        var nobs = mean.Nobs;
        var average = mean.Value;
    }

    /// <summary>
    /// Fits one repeated value through the unchecked count overload.
    /// </summary>
    public static void UncheckedCountExample()
    {
        var mean = new Mean();
        mean.UncheckedFit(5.0, 100);

        // This route trusts both arguments. The caller vouches for the value and for the count,
        // so no check runs here. Nothing catches a NaN or a negative count: they can leave a
        // partial or unreadable state, and the observation count can stop matching the data.
        var nobs = mean.Nobs;
        var average = mean.Value;
    }

    /// <summary>
    /// Fits a whole collection through the unchecked batch route.
    /// </summary>
    public static void UncheckedBatchExample()
    {
        var moments = new Moments();
        moments.UncheckedFit(new List<double> { 1.0, 2.0, 3.0, 4.0 });

        // The unchecked batch route writes into the statistic as it goes. The base class makes
        // no CloneEmpty copy and waits no merge at the end, unlike the checked route. A value
        // the statistic cannot take can therefore leave part of the batch already fitted.
        var mean = moments.Mean;
        var variance = moments.Variance;
    }

    /// <summary>
    /// Fits value-and-count pairs through the unchecked pair batch route.
    /// </summary>
    public static void UncheckedCountedBatchExample()
    {
        var mean = new Mean();

        // The base class loops over the pairs and writes each one into the statistic right
        // away, with no validation pass in front. A bad pair in the middle therefore leaves
        // the pairs before it already folded, where the checked route would have left none
        // of them folded.
        var counts = new List<KeyValuePair<double, long>>
        {
            new KeyValuePair<double, long>(2.0, 3),
            new KeyValuePair<double, long>(8.0, 1),
        };
        mean.UncheckedFit(counts);
        var nobs = mean.Nobs;
        var average = mean.Value;
    }

    /// <summary>
    /// Shows the state an unchecked invalid observation can leave behind.
    /// </summary>
    public static void InvalidVoucherExample()
    {
        var mean = new Mean();
        mean.UncheckedFit(4.0);
        mean.UncheckedFit(double.NaN);

        // The route trusts the caller, so the NaN reaches the state update. The count now says
        // two, but the average reads NaN: the statistic holds a count that no longer matches
        // readable data. A checked Fit would have thrown and kept the state from before the
        // bad call.
        var nobs = mean.Nobs;
        var average = mean.Value;
    }
}
