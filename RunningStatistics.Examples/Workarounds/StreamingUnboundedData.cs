namespace RunningStatistics.Examples.Workarounds;

/// <summary>
/// The umbrella recipe for unbounded data: fit a million seeded observations into Mean,
/// Variance, Extrema, Moments and EmpiricalCdf in constant memory. The state of each of
/// those statistics never grows with the stream. The other example shows the one
/// exception on continuous data: a CountMap keyed by doubles grows its UniqueObs without
/// bound, and the right swap is EmpiricalCdf or Histogram.
/// </summary>
public static class StreamingUnboundedData
{
    /// <summary>
    /// Draws the next standard-normal value from the given generator with Box-Muller. The
    /// guard keeps the log step finite when the draw lands at zero.
    /// </summary>
    private static double NextNormal(Random rng)
    {
        var u = rng.NextDouble();
        if (u < 1e-300)
            u = 1e-300;
        var v = rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v);
    }

    /// <summary>
    /// Fits one million seeded observations into five statistics and reads their state
    /// back. The state of every one of them stays fixed while the stream runs.
    /// </summary>
    public static void ConstantMemoryStreamExample()
    {
        // The generator sets its seed with a fixed literal, so the stream stays the same
        // on every run.
        var rng = new Random(20251130);

        var mean = new Mean();
        var variance = new Variance();
        var extrema = new Extrema();
        var moments = new Moments();
        var cdf = new EmpiricalCdf(250);

        // Each statistic keeps a fixed amount of state: a count plus a few doubles for
        // Mean, Variance, Extrema and Moments, and one fixed bin grid for the
        // EmpiricalCdf. More observations change the stored values but never the
        // state size, so a million observations cost the same memory as a billion.
        for (var i = 0; i < 1000000; i++)
        {
            var value = NextNormal(rng) * 1000.0;
            mean.Fit(value);
            variance.Fit(value);
            extrema.Fit(value);
            moments.Fit(value);
            cdf.Fit(value);
        }

        // Nobs is a long. It holds about 9.2 quintillion observations, so the count
        // keeps headroom far past any realistic stream. It never wraps into a wrong
        // count for a stream that still fits in memory.
        var meanValue = mean.Value;
        var varianceValue = variance.Value;
        var lowEnd = extrema.Min;
        var highEnd = extrema.Max;
        var skew = moments.Skewness;
        var kurt = moments.Kurtosis;
        var medianEstimate = cdf.Median;
        var ninetyNinth = cdf.Quantile(0.99);
        var count = cdf.Nobs;
    }

    /// <summary>
    /// Shows the one exception on unbounded data: a CountMap keyed by continuous doubles
    /// grows its unique-key count with the stream, and shows the swap for that case.
    /// </summary>
    public static void CountMapGrowsOnContinuousDataExample()
    {
        var rng = new Random(20251201);
        var counter = new CountMap<double>();

        // Continuous seeded draws never repeat, so every fit adds a fresh dictionary
        // entry. UniqueObs tracks the fitted count, and the map, not the statistic,
        // holds the data. This is the one running statistic that does not sit in
        // constant memory on an unbounded continuous stream.
        for (var i = 0; i < 10000; i++)
        {
            counter.Fit(rng.NextDouble());
        }

        var uniqueKeys = counter.UniqueObs;
        var fitted = counter.Nobs;

        // The swap is a statistic with fixed state: an EmpiricalCdf with a chosen bin
        // count for quantile readouts, or a Histogram with chosen edges for count
        // readouts. Both keep the same memory whatever the stream spreads over.
        var cdf = new EmpiricalCdf(250);
        var histogram = new Histogram([0.0, 0.25, 0.5, 0.75, 1.0]);
        for (var i = 0; i < 10000; i++)
        {
            var value = rng.NextDouble();
            cdf.Fit(value);
            histogram.Fit(value);
        }

        var medianEstimate = cdf.Median;
        var binCount = histogram.NumBins;
    }
}
