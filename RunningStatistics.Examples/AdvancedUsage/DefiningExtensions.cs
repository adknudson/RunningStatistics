namespace RunningStatistics.Examples.AdvancedUsage;

/// <summary>
/// Adds readouts the library does not have. Extension members can sit in the consuming project,
/// so a new readout needs no change to the library. The library keeps its own extension members
/// in its Extensions folder, and these follow the same shape: they hold no state, they cost one
/// dispatch at the call site, and their names stay clear of the members the library already has.
/// The readouts here are CoefficientOfVariation and StandardError on Variance, and
/// InterquartileRange on EmpiricalCdf.
/// </summary>
public static class DefiningExtensions
{
    /// <summary>
    /// Reads the two readouts defined over Variance and compares them with the readouts the
    /// library already has.
    /// </summary>
    public static void VarianceReadoutsExample()
    {
        var variance = new Variance();
        variance.Fit(2.0);
        variance.Fit(4.0);
        variance.Fit(6.0);

        // The library answers the sample variance 4, the mean 4, and the corrected standard
        // deviation 2 for this data.
        var sampleVariance = variance.Value;
        var mean = variance.Mean;
        var standardDeviation = variance.StandardDeviation;

        // CoefficientOfVariation divides the spread by the level, so it answers 0.5 here: the
        // spread is half the size of the average. A mean of zero sends the readout to infinity
        // when a spread exists, and to NaN when the spread is zero as well. A count below 2
        // sends it to NaN, because StandardDeviation answers NaN there and NaN carries
        // through the divide.
        var coefficient = variance.CoefficientOfVariation;

        // StandardError divides the same spread by the square root of the count, so it answers
        // 2 over the square root of 3 here. The readout shrinks as more observations arrive,
        // which is the reason it is usually reported beside a mean.
        var standardError = variance.StandardError;
    }

    /// <summary>
    /// Reads the readout defined over EmpiricalCdf over a seeded sample that clears the bin
    /// window.
    /// </summary>
    public static void EmpiricalCdfReadoutsExample()
    {
        // The generator sets its seed in advance with a fixed literal, so the sample stays the
        // same on every run.
        var rng = new Random(20251129);

        var cdf = new EmpiricalCdf(50);
        for (var i = 0; i < 200; i++)
        {
            cdf.Fit(10.0 * rng.NextDouble());
        }

        // The readout subtracts the quarter point from the three-quarter point of the fitted
        // distribution. Both ends therefore come off the bin grid, so the answer is an estimate, the
        // same way every other EmpiricalCdf quantile readout is one. It answers NaN while the
        // count sits below the bin count, the window the quantile readouts share.
        var interquartileRange = cdf.InterquartileRange;

        // The spread stays below the range the exact extremes give, because the two ends sit
        // inside the sample rather than at its ends.
        var fullRange = cdf.Max - cdf.Min;
    }

    // The extension members live in the consuming project, so the library keeps its files
    // untouched. A readout added here needs no new state in any statistic and compiles with
    // the library as it is. Each member costs one interface dispatch at the call site, the
    // same cost the library's own extension members carry. The names are new, so no readout
    // below hides a member the library already has.
    extension(Variance variance)
    {
        /// <summary>
        /// The standard deviation over the mean: the spread measured as a fraction of the level.
        /// </summary>
        public double CoefficientOfVariation => variance.StandardDeviation / variance.Mean;

        /// <summary>
        /// The corrected standard deviation over the square root of the count, the uncertainty
        /// usually reported beside a mean.
        /// </summary>
        public double StandardError => variance.StandardDeviation / Math.Sqrt(variance.Nobs);
    }

    extension(EmpiricalCdf empiricalCdf)
    {
        /// <summary>
        /// The distance between the quarter point and the three-quarter point of the fitted
        /// distribution, both read off the bin grid.
        /// </summary>
        public double InterquartileRange => empiricalCdf.Quantile(0.75) - empiricalCdf.Quantile(0.25);
    }
}
