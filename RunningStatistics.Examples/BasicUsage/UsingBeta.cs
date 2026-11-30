namespace RunningStatistics.Examples.BasicUsage;

/// <summary>
/// Shows the Beta statistic: Bernoulli trials fitted one at a time, the bulk call that adds
/// whole counts, the readouts Successes, Failures, Mean, Median, Mode, and Variance with the
/// counts their thresholds need, and a credible interval built from Quantile and Cdf.
/// </summary>
public static class UsingBeta
{
    /// <summary>
    /// Fits a seeded run of Bernoulli trials one at a time and reads the two counts.
    /// </summary>
    public static void BernoulliTrialExample()
    {
        // The generator sets its seed in advance with a fixed literal, so the trial run
        // stays the same on every run.
        var rng = new Random(20251129);

        var trials = new Beta();
        for (var i = 0; i < 100; i++)
        {
            // Fit takes one bool: true records a success and false records a failure. The
            // draw sends the trials to the success side a little over half of the time.
            trials.Fit(rng.NextDouble() < 0.6);
        }

        // Successes and Failures count the two outcome kinds. Nobs is their sum, so the
        // pair and the total all describe the same fitted trials.
        var successes = trials.Successes;
        var failures = trials.Failures;
        var nobs = trials.Nobs;
    }

    /// <summary>
    /// Adds known counts with the bulk call in one step.
    /// </summary>
    public static void BulkFitExample()
    {
        var beta = new Beta();

        // The bulk call adds one block of successes and one block of failures in a single
        // step. The state then matches the same number of single fits of true and false, so
        // a caller who already counted its trials can skip the per-trial loop.
        beta.Fit(30, 20);

        var successes = beta.Successes;
        var failures = beta.Failures;
    }

    /// <summary>
    /// Shows which readouts stay NaN and why, while the two counts grow.
    /// </summary>
    public static void ReadoutThresholdExample()
    {
        var beta = new Beta();
        beta.Fit(5, 0);

        // With only successes the mean is defined and reads 1, since it is the ratio of the
        // successes to all observations. Median and Variance need at least one success and
        // one failure, so they answer NaN. Mode needs both counts above 1, so it answers
        // NaN too.
        var mean = beta.Mean;
        var median = beta.Median;
        var variance = beta.Variance;
        var mode = beta.Mode;

        beta.Fit(0, 1);

        // One failure closes the first gap, so Median and Variance now report numbers.
        // Median is Quantile(0.5) of the fitted belief. Mode still answers NaN because
        // its threshold sits at 2 for both counts: the Beta density has no interior peak
        // until both shape parameters pass 1.
        var medianNow = beta.Median;
        var varianceNow = beta.Variance;
        var modeStill = beta.Mode;

        beta.Fit(2, 2);

        // With both counts above 1, Mode reports the peak of the fitted density.
        var modeNow = beta.Mode;
    }

    /// <summary>
    /// States a credible interval for the unknown success probability with Quantile and
    /// reads one side of the fitted belief with Cdf.
    /// </summary>
    public static void CredibleIntervalExample()
    {
        var beta = new Beta();

        // The bulk call stands in for a long run of trials: 60 successes out of 100 draws.
        beta.Fit(60, 40);

        // The fitted Beta distribution is the belief about the unknown success probability.
        // Quantile maps probabilities onto points of that belief, so these two points bound
        // the interval that holds the probability with chance 0.95.
        var lowerEnd = beta.Quantile(0.025);
        var upperEnd = beta.Quantile(0.975);

        // Cdf runs the same belief forwards: it answers the probability that the unknown
        // success probability sits at or below the point. A point below one half carries
        // little probability for data this biased towards success.
        var probabilityAtOrBelowHalf = beta.Cdf(0.5);
    }
}
