namespace RunningStatistics.Examples.AdvancedUsage;

/// <summary>
/// Shows that one CountMap can stand in for many other statistics. The map keeps the exact
/// histogram of everything it fitted: every unique observation and its count. That state is
/// the whole story of the stream, so it answers the readouts of several statistics itself,
/// and it replays into any other statistic. A CountMap iterates over value-and-count pairs,
/// and every statistic has a Fit overload over such pairs, so feeding the map to a statistic
/// rebuilds the original stream there at one weighted fit per unique value. The trade-off
/// against the binned statistics is memory: the map keeps one entry per unique observation,
/// so it is exact but grows with the data, while EmpiricalCdf and Histogram stay small and
/// approximate.
/// </summary>
public static class DerivingStatisticsFromCountMap
{
    /// <summary>
    /// Reads the summaries the map answers from its own state: the ordered readouts (mode,
    /// median, extremes, quantiles) and the numeric extensions (Mean, Sum, Variance,
    /// StandardDeviation, Skewness, Kurtosis, ExcessKurtosis).
    /// </summary>
    public static void SummariesFromOneMapExample()
    {
        var observations = new CountMap<double>();
        observations.Fit(1.0, 3);
        observations.Fit(2.0, 7);
        observations.Fit(3.5, 5);
        observations.Fit(9.0, 2);

        // The map answers the ordered readouts of its own: the mode is the key with the
        // highest count, the median is the observation at the middle weight, and the
        // extremes are the smallest and largest fitted keys.
        var mode = observations.Mode;
        var median = observations.Median;
        var lowEnd = observations.MinKey;
        var highEnd = observations.MaxKey;

        // One quantile readout covers any probability, so the map stands in for the
        // EmpiricalCdf quantile, exactly: it scans the stored counts, not a bin grid.
        var ninetiethPercent = observations.Quantile(0.9);

        // These calls are the library's CountMapExtensions members. They widen numeric keys
        // to double and fold them through Mean, Variance and Moments, so the weighted
        // counts enter exactly as a plain stream would.
        var mean = observations.Mean();
        var sum = observations.Sum();
        var variance = observations.Variance();
        var standardDeviation = observations.StandardDeviation();
        var skewness = observations.Skewness();
        var kurtosis = observations.Kurtosis();
        var excessKurtosis = observations.ExcessKurtosis();

        // Cross-check: a Moments fed the same data answers the same skewness. The two
        // routes fold floating-point sums in a different order, so compare with a
        // tolerance, never with an exact equality.
        var moments = new Moments();
        moments.Fit(1.0, 3);
        moments.Fit(2.0, 7);
        moments.Fit(3.5, 5);
        moments.Fit(9.0, 2);
        var skewnessAgrees = Math.Abs(moments.Skewness - skewness) < 1e-12;
    }

    /// <summary>
    /// Feeds the map itself to other statistics. Iterating a CountMap hands out value-and-count
    /// pairs, which are the weighted-fit form every statistic's Fit overload takes, so one map
    /// can rebuild the stream inside any statistic.
    /// </summary>
    public static void FeedTheMapToOtherStatisticsExample()
    {
        var observations = new CountMap<double>();
        observations.Fit(1.0, 3);
        observations.Fit(2.0, 7);
        observations.Fit(3.5, 5);
        observations.Fit(9.0, 2);

        // The replay costs one weighted fit per unique observation, not one fit per
        // observation of the original stream: the map already collapsed the repeats
        // into counts.
        var moments = new Moments();
        moments.Fit(observations);
        var momentsMean = moments.Mean;

        // The map's own extremes answer the same numbers the Extrema keeps, so the
        // Extrema replay only matters when the caller wants the Extrema object itself,
        // for example to merge with another Extrema.
        var extrema = new Extrema();
        extrema.Fit(observations);
        var extremaRange = extrema.Range;

        // Binning the map is how a coarse picture of an exact one is made. The histogram
        // keeps its fixed bins while the map grows with the unique observations.
        var histogram = new Histogram([0.0, 2.0, 5.0, 10.0]);
        histogram.Fit(observations);
        foreach (var bin in histogram)
        {
            var binNobs = bin.Nobs;
        }

        // The two distribution statistics answer the same kind of question with different
        // accuracy: the map scans its stored counts, so its quantile and Cdf readouts are
        // exact, while the EmpiricalCdf answers off a bin grid and needs at least numBins
        // observations before its quantile readouts are defined.
        var empiricalCdf = new EmpiricalCdf(10);
        empiricalCdf.Fit(observations);
        var exactMedian = observations.Median;
        var estimatedMedian = empiricalCdf.Median;
        var exactShare = observations.Cdf(2.0);
        var estimatedShare = empiricalCdf.Cdf(2.0);
    }

    /// <summary>
    /// Builds a CountMap from another statistic instead of the other way around. A Histogram
    /// answers counts per bin, and those pairs feed a fresh map as they stand, so a map can
    /// summarize the bins of a binned statistic.
    /// </summary>
    public static void MapFromAnotherStatisticExample()
    {
        var histogram = new Histogram([0.0, 2.0, 5.0, 10.0]);
        histogram.Fit(1.0, 3);
        histogram.Fit(2.0, 7);
        histogram.Fit(3.5, 5);
        histogram.Fit(9.0, 2);

        // The bin midpoints stand in for the lost per-observation values, so a map keyed
        // by midpoint summarizes the bins. This is a lossy step: the binned counts cannot
        // recover the exact observations that fell inside a bin.
        var binCounts = new CountMap<double>();
        foreach (var bin in histogram)
        {
            binCounts.Fit(bin.Midpoint, bin.Nobs);
        }

        var modeBinMidpoint = binCounts.Mode;
    }
}
