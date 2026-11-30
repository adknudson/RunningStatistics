namespace RunningStatistics.Examples.CommonInterface;

/// <summary>
/// Shows the four Fit routes on the Mean and the Moments statistics: the single value, the
/// value with a count, the batch of values, and the batch of value-and-count pairs. Each
/// route fits a different shape of incoming data. The checked batch routes promise that they
/// apply every value of a batch or apply none of it.
/// </summary>
public static class FitOverloadPatterns
{
    /// <summary>
    /// Fits one value at a time through the single-value route.
    /// </summary>
    public static void SingleValueExample()
    {
        var mean = new Mean();
        mean.Fit(2.0);
        mean.Fit(4.0);

        // The single-value route is the plain choice when observations arrive one at a time,
        // for example from a sensor or a stream reader. The route checks the value before it
        // stores it. A NaN or an infinity therefore throws, and the statistic keeps its old state.
        var nobs = mean.Nobs;
        var average = mean.Value;

        var moments = new Moments();
        moments.Fit(3.0);
        moments.Fit(5.0);

        // The same route works on every statistic. Pick it when the caller has no count and
        // no collection to hand over, only the next observation.
        var momentsNobs = moments.Nobs;
        var momentsMean = moments.Mean;
    }

    /// <summary>
    /// Fits one value many times in one step through the count overload.
    /// </summary>
    public static void CountOverloadExample()
    {
        var mean = new Mean();
        mean.Fit(5.0, 100);

        // The count overload folds one repeated value in one step. Pick this route when the
        // caller already counted the repeats and does not want to loop over them one by one.
        // It fits when the caller reads a histogram bin or a run of equal measurements. The
        // state then matches a hundred single fits of the same value.
        var nobs = mean.Nobs;
        var average = mean.Value;

        var moments = new Moments();
        moments.Fit(7.0, 3);

        // A count of zero changes nothing, so a statistic keeps the state it had. The route
        // checks the count too: a negative count throws before the statistic changes.
        moments.Fit(9.0, 0);
        var momentsNobs = moments.Nobs;
    }

    /// <summary>
    /// Fits a whole collection of values in one call.
    /// </summary>
    public static void BatchExample()
    {
        var mean = new Mean();
        mean.Fit(new List<double> { 2.0, 4.0, 6.0 });

        // The batch route takes any iterable, so a generator that hands out one value at a
        // time works without the caller building a list first. Pick this route when the data
        // already lives in a collection or a stream and the caller wants one call for it.
        var nobs = mean.Nobs;
        var average = mean.Value;

        var moments = new Moments();
        moments.Fit(new List<double> { 1.0, 2.0, 3.0, 4.0 });

        // The checked batch routes keep an all-or-nothing promise. The base class folds the
        // batch into a CloneEmpty copy and merges that copy only after it validates every value.
        // A rejected value therefore throws before any of the batch reaches the statistic.
        var meanValue = moments.Mean;
        var variance = moments.Variance;
    }

    /// <summary>
    /// Shows that a rejected batch leaves the statistic exactly as it was.
    /// </summary>
    public static void RejectedBatchExample()
    {
        var mean = new Mean();
        mean.Fit(2.0);
        mean.Fit(4.0);

        // The batch holds a NaN, so the route throws before it stores any value. The count and
        // the average stay at the two observations fitted before the call, which is what the
        // all-or-nothing promise means for the caller.
        try
        {
            mean.Fit(new List<double> { 6.0, double.NaN, 8.0 });
        }
        catch (ArgumentException)
        {
            // Nothing to undo here. The route never touched the statistic.
        }

        var nobs = mean.Nobs;
        var average = mean.Value;
    }

    /// <summary>
    /// Fits observations that arrive with their counts, as pairs.
    /// </summary>
    public static void CountedBatchExample()
    {
        var mean = new Mean();

        // The pair batch route takes the shape a frequency table produces: each pair holds one
        // observation and the count of times it was seen. Pick this route when the caller
        // already compressed the data into repeats, so the fold sees one pair per distinct
        // value instead of one entry per repeat.
        var counts = new List<KeyValuePair<double, long>>
        {
            new KeyValuePair<double, long>(2.0, 3),
            new KeyValuePair<double, long>(8.0, 1),
        };
        mean.Fit(counts);
        var nobs = mean.Nobs;
        var average = mean.Value;

        var moments = new Moments();
        moments.Fit(counts);

        // The route validates every observation and every count before it applies the batch, so
        // the statistic still ends all-or-nothing on pairs.
        var momentsNobs = moments.Nobs;
        var momentsMean = moments.Mean;
    }
}
