namespace RunningStatistics.Examples.BasicUsage;

/// <summary>
/// Shows the Variance statistic: the unbiased sample variance, the mean, the standard deviation,
/// a weighted fit over a constant dataset, and the merge of two partly filled statistics.
/// </summary>
public static class UsingVariance
{
    /// <summary>
    /// Fits three values and reads the sample variance, the mean, and the standard deviation.
    /// </summary>
    public static void SampleVarianceExample()
    {
        var variance = new Variance();
        variance.Fit(2.0);
        variance.Fit(4.0);
        variance.Fit(6.0);

        // Value returns the unbiased sample variance. The update keeps the squared deviations
        // about the running mean and divides them by Nobs minus 1, the Bessel correction.
        // StandardDeviation returns the corrected root, so the variance is 4 and the root is
        // 2 for this data.
        var sampleVariance = variance.Value;
        var standardDeviation = variance.StandardDeviation;
        var mean = variance.Mean;
    }

    /// <summary>
    /// Shows that the spread readouts need two observations before they report a number.
    /// </summary>
    public static void BelowTwoExample()
    {
        var variance = new Variance();

        // The spread of one observation is undefined, so Value and StandardDeviation hand back
        // NaN until the count reaches 2. The mean needs only one observation.
        var emptyVariance = variance.Value;
        var emptyDeviation = variance.StandardDeviation;

        variance.Fit(3.0);
        var oneVariance = variance.Value;
        var mean = variance.Mean;

        variance.Fit(3.0);
        var twoVariance = variance.Value;
    }

    /// <summary>
    /// Fits a constant dataset through the weighted count overload and shows the zero spread.
    /// </summary>
    public static void ConstantDatasetExample()
    {
        // The count overload adds one value many times in one step. Ten equal observations
        // leave no spread, so the variance and the standard deviation both read back 0.
        var variance = new Variance();
        variance.Fit(7.0, 10);

        var sampleVariance = variance.Value;
        var standardDeviation = variance.StandardDeviation;
        var nobs = variance.Nobs;
    }

    /// <summary>
    /// Merges two partly filled variances.
    /// </summary>
    public static void MergeExample()
    {
        var first = new Variance();
        first.Fit(1.0);
        first.Fit(2.0);

        var second = new Variance();
        second.Fit(9.0, 3);

        // Merge joins the two states in one pairwise update. It blends both means and adds the
        // shift between them, so the merged statistic answers like one statistic that saw the
        // five observations of both sides. The variance does not depend on the order of the
        // observations.
        first.Merge(second);
        var sampleVariance = first.Value;
        var mean = first.Mean;
        var nobs = first.Nobs;
    }
}
