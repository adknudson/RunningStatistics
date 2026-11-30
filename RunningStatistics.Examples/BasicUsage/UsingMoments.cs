namespace RunningStatistics.Examples.BasicUsage;

/// <summary>
/// Shows the Moments statistic. Fits a seeded normal sample and reads the mean, the variance,
/// the standard deviation, the skewness, and the kurtosis. Covers the batch fit and the
/// observation thresholds below which each readout reports NaN.
/// </summary>
public static class UsingMoments
{
    /// <summary>
    /// Fits a seeded normal sample and reads every shape readout.
    /// </summary>
    public static void NormalSampleExample()
    {
        // The generator sets its seed in advance with a fixed literal, so the sample stays the
        // same on every run. The test project seeds its generators the same way.
        var rng = new Random(20251129);

        var moments = new Moments();
        for (var i = 0; i < 1000; i++)
        {
            // Box-Muller turns two uniform draws into one standard-normal draw. The guard
            // keeps the log finite when a draw reads zero.
            var u = rng.NextDouble();
            var v = rng.NextDouble();
            if (u < 1e-300) u = 1e-300;
            var z = Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v);

            // The shift and the scale move the standard normal to mean 25 and standard
            // deviation 5.
            moments.Fit(25.0 + 5.0 * z);
        }

        // Mean needs one observation. Variance and StandardDeviation need two. Skewness needs
        // three, because two points cannot say which way they lean. Kurtosis and
        // ExcessKurtosis need four, because three points have no tail to weigh. The sample
        // holds 1000 observations, so every readout below reports a number.
        var mean = moments.Mean;
        var variance = moments.Variance;
        var standardDeviation = moments.StandardDeviation;
        var skewness = moments.Skewness;
        var kurtosis = moments.Kurtosis;
        var excessKurtosis = moments.ExcessKurtosis;

        // A normal distribution has no lean and a standard tail weight, so the skewness sits
        // near 0 and the kurtosis sits near 3. The excess kurtosis measures the tail weight
        // against the Gaussian, so it sits near 0 too.
    }

    /// <summary>
    /// Stops a small sample below each threshold and shows the NaN readouts.
    /// </summary>
    public static void ThresholdExample()
    {
        var moments = new Moments();

        // A fresh statistic reports NaN for every readout.
        var mean0 = moments.Mean;
        var variance0 = moments.Variance;
        var skewness0 = moments.Skewness;
        var kurtosis0 = moments.Kurtosis;

        moments.Fit(4.0);

        // One observation sets the mean but leaves no spread, so the variance, the skewness,
        // and the kurtosis all stay NaN.
        var mean1 = moments.Mean;
        var variance1 = moments.Variance;
        var skewness1 = moments.Skewness;
        var kurtosis1 = moments.Kurtosis;

        moments.Fit(6.0);

        // Two observations set the sample variance at 2 and the standard deviation at its
        // square root. Skewness still reads NaN because two points cannot lean.
        var variance2 = moments.Variance;
        var standardDeviation2 = moments.StandardDeviation;
        var skewness2 = moments.Skewness;

        // A constant dataset also sends NaN back from the skewness and the kurtosis getters,
        // even past their thresholds, because those measures divide by the spread.
    }

    /// <summary>
    /// Fits a whole collection in one call.
    /// </summary>
    public static void BatchFitExample()
    {
        var moments = new Moments();
        moments.Fit(new List<double> { 1.0, 2.0, 3.0, 4.0, 10.0 });

        // The batch route reads every observation before it checks any of them, so it keeps
        // the collection in a list. A one-shot generator therefore works, but the route
        // buffers it in memory. The fold ends in the two-pass shape, so the readouts stay
        // accurate even for badly offset data.
        var mean = moments.Mean;
        var variance = moments.Variance;
        var skewness = moments.Skewness;
        var kurtosis = moments.Kurtosis;
    }
}
