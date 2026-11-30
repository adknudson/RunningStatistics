namespace RunningStatistics.Examples.BasicUsage;

/// <summary>
/// Shows the Normal statistic. Fits a seeded Box-Muller normal sample and reads the mean,
/// the variance, and the standard deviation. Uses Pdf, Cdf, and Quantile as the fitted
/// model: a z-score under the fitted distribution and a model-based interval. Covers the
/// observation thresholds below which the readouts report NaN.
/// </summary>
public static class UsingNormal
{
    /// <summary>
    /// Fits a seeded normal sample, reads the three state getters, and answers the model
    /// functions at one point and at two probability levels.
    /// </summary>
    public static void NormalSampleExample()
    {
        // The generator sets its seed in advance with a fixed literal, so the sample stays
        // the same on every run.
        var rng = new Random(20251129);

        var normal = new Normal();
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
            normal.Fit(25.0 + 5.0 * z);
        }

        // Mean needs one observation. Variance returns the unbiased sample variance and
        // needs two. StandardDeviation is its square root, so it needs two as well.
        // The sample holds 1000 observations, so every readout below reports a number.
        var mean = normal.Mean;
        var variance = normal.Variance;
        var standardDeviation = normal.StandardDeviation;

        // The z-score measures how far one point sits from the fitted mean, in units of the
        // fitted standard deviation. The model functions read that same fitted state. Cdf
        // answers the probability that an observation falls at or below the point, and Pdf
        // answers the density of the fitted model there.
        var zScore = (30.0 - normal.Mean) / normal.StandardDeviation;
        var probabilityAtOrBelow = normal.Cdf(30.0);
        var densityAtPoint = normal.Pdf(30.0);

        // Quantile runs the model backwards: it maps a probability to the point that holds
        // it. These two ends bound the middle 95 percent of the fitted distribution.
        var lowerEnd = normal.Quantile(0.025);
        var upperEnd = normal.Quantile(0.975);
    }

    /// <summary>
    /// Reads a fresh statistic and shows where each readout starts to report a number.
    /// </summary>
    public static void ThresholdExample()
    {
        var normal = new Normal();

        // A fresh statistic holds no observation, so the mean is undefined and Mean hands
        // back NaN. The spread of no observations is undefined too. The count check behind
        // Mean and Variance is what sends both NaN here.
        var emptyMean = normal.Mean;
        var emptyVariance = normal.Variance;

        normal.Fit(4.0);

        // One observation sets the mean but leaves no spread to average, so Variance and
        // StandardDeviation stay NaN. The model functions read the standard deviation, so
        // they answer NaN as long as the count sits below 2.
        var oneMean = normal.Mean;
        var oneVariance = normal.Variance;

        normal.Fit(6.0);

        // The second observation closes the gap. The sample variance of 4 and 6 is 2, and
        // the standard deviation is its square root.
        var twoVariance = normal.Variance;
        var twoDeviation = normal.StandardDeviation;
    }
}
