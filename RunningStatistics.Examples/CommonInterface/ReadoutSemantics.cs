namespace RunningStatistics.Examples.CommonInterface;

/// <summary>
/// Shows what the readouts report when a statistic holds too few observations. The double
/// readouts hand back NaN below their thresholds. The generic Extrema has no NaN to hand
/// back. Its Min and Max therefore throw, and its TryGetMin and TryGetMax route reports whether a
/// value exists instead. The decimal sum mean throws too, because decimal has no NaN.
/// </summary>
public static class ReadoutSemantics
{
    /// <summary>
    /// Reads a fresh mean and stops a small sample below each Moments threshold.
    /// </summary>
    public static void TooFewObservationsExample()
    {
        var mean = new Mean();

        // The mean needs one observation. With zero observations the average is undefined. A
        // double readout has NaN to stand in, so Value hands back NaN.
        var emptyAverage = mean.Value;

        mean.Fit(5.0);
        var oneAverage = mean.Value;

        var moments = new Moments();

        // Each Moments readout guards on its own threshold. The mean needs one observation, the
        // variance and the standard deviation need two, the skewness needs three, and the
        // kurtosis needs four. Below its threshold a readout hands back NaN.
        moments.Fit(4.0);
        var mean1 = moments.Mean;
        var variance1 = moments.Variance;
        var skewness1 = moments.Skewness;

        moments.Fit(6.0);
        var variance2 = moments.Variance;
        var standardDeviation2 = moments.StandardDeviation;
        var skewness2 = moments.Skewness;

        moments.Fit(9.0);
        var skewness3 = moments.Skewness;
        var kurtosis3 = moments.Kurtosis;

        moments.Fit(11.0);
        var kurtosis4 = moments.Kurtosis;

        // ExcessKurtosis subtracts 3 from the kurtosis, so it is NaN wherever the kurtosis is
        // NaN and needs the same four observations.
        var excessKurtosis = moments.ExcessKurtosis;

        var constant = new Moments();
        constant.Fit(3.0, 10);

        // A constant dataset passes the count thresholds. The skewness and the kurtosis still
        // send NaN back, because those measures divide by the spread and the spread is zero here.
        var constantSkewness = constant.Skewness;
        var constantKurtosis = constant.Kurtosis;
    }

    /// <summary>
    /// Reads an empty plain Extrema.
    /// </summary>
    public static void EmptyExtremaExample()
    {
        var extrema = new Extrema();

        // The example fitted no observation yet, so none exists to report. The plain double Extrema
        // hands back NaN for both extremes, and Range subtracts those NaN readouts and stays
        // NaN. The two tie counts read back zero.
        var min = extrema.Min;
        var max = extrema.Max;
        var range = extrema.Range;
        var minCount = extrema.MinCount;
    }

    /// <summary>
    /// Reads a generic Extrema<double> through the TryGet out-parameter route.
    /// </summary>
    public static void TryGetExtremaExample()
    {
        var extrema = new Extrema<double>();

        // The generic Extrema cannot hand back a NaN, because its observation type is a type
        // variable with no NaN of its own. Its Min and Max properties therefore throw on an
        // empty statistic. TryGetMin and TryGetMax are the non-throwing route: they store the
        // extreme in the out parameter and return whether a value exists.
        if (extrema.TryGetMin(out var smallest))
        {
            var useSmallest = smallest;
        }

        extrema.Fit(3.0);
        extrema.Fit(8.0);

        // The statistic holds observations now, so the call returns true and the out parameter
        // receives the maximum 8.
        if (extrema.TryGetMax(out var largest))
        {
            var useLargest = largest;
        }
    }

    /// <summary>
    /// Shows the decimal sum mean, which throws instead of handing back NaN.
    /// </summary>
    public static void DecimalSumExample()
    {
        var totals = new Sum<decimal>();
        totals.Fit(1.25m);
        totals.Fit(2.75m);

        // With observations fitted the decimal division is defined, so the mean reads back
        // 2. The readout keeps the decimal type, which is why it cannot borrow a NaN.
        var average = totals.Mean;

        var fresh = new Sum<decimal>();

        // decimal has no NaN values, so an empty decimal sum has no proxy for an undefined
        // average. The readout throws a DivideByZeroException instead, and the message names
        // the zero count. The double sum keeps its NaN stand-in for the same case.
        try
        {
            var undefined = fresh.Mean;
        }
        catch (DivideByZeroException)
        {
            // This branch stands in for the NaN that a double readout would return.
        }

        var nobs = fresh.Nobs;
    }
}
