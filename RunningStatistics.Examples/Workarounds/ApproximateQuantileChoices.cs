namespace RunningStatistics.Examples.Workarounds;

/// <summary>
/// Three routes to quantiles over seeded data. EmpiricalCdf keeps fixed bins for an
/// unbounded continuous stream. Histogram keeps chosen edges when the bounds are known.
/// CountMap{double} answers exact quantiles when the value set is small and discrete.
/// Each route trades memory for accuracy in its own way. The last method merges two
/// histograms with different edges through InexactMerge and states what that merge
/// gives up.
/// </summary>
public static class ApproximateQuantileChoices
{
    /// <summary>
    /// Draws the next standard-normal value from the given generator with Box-Muller.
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
    /// Route one: EmpiricalCdf for an unbounded continuous stream. The memory is the
    /// bin grid, whatever the stream spreads over.
    /// </summary>
    public static void EmpiricalCdfRouteExample()
    {
        var rng = new Random(20251130);
        var cdf = new EmpiricalCdf(200);

        // Normal draws cross no fixed bounds, so only a statistic with fixed bins fits
        // this stream. The state is one grid of 200 doubles, whatever the values reach.
        for (var i = 0; i < 2000; i++)
        {
            cdf.Fit(NextNormal(rng) * 1000.0);
        }

        // Accuracy: every quantile is an estimate on the bin grid. More bins mean a
        // finer grid and a better estimate, and the cost stays one fixed grid per
        // statistic.
        var median = cdf.Median;
        var ninetyNinth = cdf.Quantile(0.99);
        var probabilityBelowZero = cdf.Cdf(0.0);
    }

    /// <summary>
    /// Route two: Histogram with chosen edges, for a stream whose bounds are known in
    /// advance.
    /// </summary>
    public static void HistogramRouteExample()
    {
        var rng = new Random(20251130);
        var histogram = new Histogram([0.0, 250.0, 500.0, 750.0, 1000.0]);

        // The stream runs past the top edge on purpose, so the out-of-bounds counters
        // show what the grid missed. Memory is one count per bin, cheaper than a CDF
        // grid. A value outside the edges reaches only a counter, and that counter
        // holds no position for it.
        for (var i = 0; i < 2000; i++)
        {
            histogram.Fit(rng.NextDouble() * 1200.0);
        }

        var (lowerOut, upperOut) = histogram.OutOfBoundsCounts;

        // Approximate quantile: walk the bins until the running count passes half the
        // observations. That bin holds the median, and its midpoint stands in for
        // where the observations inside the bin fell.
        var half = histogram.Nobs / 2;
        var running = 0L;
        var medianEstimate = double.NaN;
        foreach (var bin in histogram.Bins)
        {
            running += bin.Nobs;
            if (running >= half)
            {
                medianEstimate = bin.Midpoint;
                break;
            }
        }
    }

    /// <summary>
    /// Route three: CountMap<double> for a small discrete value set, where the quantiles
    /// come out exact.
    /// </summary>
    public static void CountMapRouteExample()
    {
        var rng = new Random(20251130);
        var counter = new CountMap<double>();
        var levels = new List<double> { 10.0, 20.0, 30.0, 40.0 };

        // The stream draws from four levels only. Because the map keeps one entry per
        // level, its memory stays at the size of the value set and the map keeps every
        // observation count whole. That is what makes the quantiles below exact, not
        // estimates.
        for (var i = 0; i < 2000; i++)
        {
            var pick = (int)(rng.NextDouble() * 4.0);
            counter.Fit(levels[pick]);
        }

        var median = counter.Median;
        var ninetyFifth = counter.Quantile(0.95);
        var mostFrequent = counter.Mode;

        // This route only fits discrete streams. A continuous stream adds a new key per
        // observation, so the map grows without bound. The EmpiricalCdf and Histogram
        // routes above avoid that growth.
        var uniqueKeys = counter.UniqueObs;
    }

    /// <summary>
    /// Merges two histograms with different edges through InexactMerge and states what
    /// the merge gives up.
    /// </summary>
    public static void InexactMergeOfGridsExample()
    {
        var rng = new Random(20251130);

        var fine = new Histogram([0.0, 25.0, 50.0, 75.0, 100.0]);
        var coarse = new Histogram([0.0, 50.0, 100.0]);
        for (var i = 0; i < 400; i++)
        {
            fine.Fit(rng.NextDouble() * 100.0);
        }
        for (var i = 0; i < 400; i++)
        {
            coarse.Fit(rng.NextDouble() * 100.0);
        }

        // The exact Merge refuses this pair: the bins differ, and counts that sit on
        // different grids cannot be added without a guess. InexactMerge opts into that
        // guess. It replays each source bin's count at that bin's midpoint.
        fine.InexactMerge(coarse);

        // What it gives up: every observation from the source side takes its bin
        // midpoint as its value, so bin membership in the result is approximate. The
        // observation totals and the out-of-bounds counters stay exact, and the
        // receiver's own bins keep their own history untouched.
        var totalNobs = fine.Nobs;
        var binCount = fine.NumBins;
    }
}
