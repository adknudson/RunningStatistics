namespace RunningStatistics.Examples.BasicUsage;

/// <summary>
/// Shows the EmpiricalCdf statistic: the default chain of 200 bins against a custom bin
/// count, the NumBins, Median, Quantile, and Cdf readouts, the exact Min and Max the chain
/// keeps beside them, and the merge of two chains that share their bin count.
/// </summary>
public static class UsingEmpiricalCdf
{
    /// <summary>
    /// Fits a seeded normal sample into the default 200 bins and reads the quantile and
    /// CDF readouts beside the exact extremes.
    /// </summary>
    public static void DefaultBinsExample()
    {
        // The default constructor builds a chain of 200 bins. The chain keeps a sorted
        // sample of one window of observations and blends every full window into it, so
        // the memory stays fixed no matter how long the stream runs.
        var cdf = new EmpiricalCdf();

        var rng = new Random(20251129);
        for (var i = 0; i < 1000; i++)
        {
            // Box-Muller turns two uniform draws into one standard-normal draw. The guard
            // keeps the log finite when a draw reads zero.
            var u = rng.NextDouble();
            var v = rng.NextDouble();
            if (u < 1e-300) u = 1e-300;
            var z = Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v);
            cdf.Fit(25.0 + 5.0 * z);
        }

        var binCount = cdf.NumBins;

        // Quantile answers on the bin grid, so it estimates the distribution: between the
        // bins it interpolates, and the blends only keep a fixed-size sample of the stream.
        // The estimate needs one full flush, so it answers NaN while the count sits below
        // the bin count.
        var quarterPoint = cdf.Quantile(0.25);
        var median = cdf.Median;
        var probabilityAtOrBelow = cdf.Cdf(25.0);

        // Min and Max sit in an Extrema chain that sees every observation, so they stay
        // exact while the quantile and CDF readouts above approximate.
        var min = cdf.Min;
        var max = cdf.Max;
    }

    /// <summary>
    /// Builds a coarser chain with a custom bin count and shows the NaN window before the
    /// first flush.
    /// </summary>
    public static void CustomBinsExample()
    {
        // The constructor argument picks the bin count, so a smaller chain runs on a
        // coarser grid and a bigger one answers in finer steps. The count must sit at 2
        // or above.
        var coarse = new EmpiricalCdf(50);

        // The estimate needs one full flush to touch every bin, so the readouts answer
        // NaN while the count sits below 50. The extremes stay exact inside that window
        // already, because the Extrema chain needs no flush.
        coarse.Fit(3.0);
        coarse.Fit(7.0);
        var earlyMedian = coarse.Median;
        var exactMin = coarse.Min;
        var exactMax = coarse.Max;

        // One uniform window fills the rest of the first flush, so the readouts become
        // defined past it.
        var rng = new Random(20251129);
        for (var i = 0; i < 50; i++)
        {
            coarse.Fit(10.0 * rng.NextDouble());
        }

        var medianNow = coarse.Median;
        var binCount = coarse.NumBins;
    }

    /// <summary>
    /// Merges two chains that share their bin count, then merges a pair that does not.
    /// </summary>
    public static void MergeExample()
    {
        // Two chains over one stream split in halves: each saw part of the data. A merge
        // only joins bins with bins, so both sides must share their bin count.
        var firstHalf = new EmpiricalCdf(100);
        var rng = new Random(20251129);
        for (var i = 0; i < 500; i++)
        {
            firstHalf.Fit(10.0 * rng.NextDouble());
        }

        var secondHalf = new EmpiricalCdf(100);
        var otherRng = new Random(20251130);
        for (var i = 0; i < 500; i++)
        {
            secondHalf.Fit(10.0 * otherRng.NextDouble());
        }

        // Merge blends the matching bins and replays the source's unflushed tail, so the
        // result answers like one chain that saw both halves. A differing bin count makes
        // Merge throw and leaves the receiver untouched.
        firstHalf.Merge(secondHalf);
        var mergedMedian = firstHalf.Median;
        var mergedMax = firstHalf.Max;

        // InexactMerge takes the mismatched pair instead. It resamples the source's
        // quantile curve onto the receiver's bin grid, so the merged readouts inherit an
        // approximation of the source. The counts and the extremes stay exact even there.
        var source = new EmpiricalCdf(40);
        var thirdRng = new Random(20251131);
        for (var i = 0; i < 80; i++)
        {
            source.Fit(10.0 * thirdRng.NextDouble());
        }
        firstHalf.InexactMerge(source);

        var mergedNobs = firstHalf.Nobs;
    }
}
