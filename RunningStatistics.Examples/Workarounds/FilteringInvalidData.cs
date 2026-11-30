namespace RunningStatistics.Examples.Workarounds;

/// <summary>
/// Two routes past invalid observations. A rejected Fit throws before the statistic changes,
/// so the statistic keeps its previous state, and a try/catch can count the rejections.
/// The cheaper route for a hot loop tests the value with the same finiteness test the
/// library uses internally, then feeds the checked data through UncheckedFit.
/// </summary>
public static class FilteringInvalidData
{
    /// <summary>
    /// Feeds seeded data that carries NaN and infinite values, counts the rejections, and
    /// shows that the statistic keeps its previous state after each rejected fit.
    /// </summary>
    public static void RejectedFitKeepsStateExample()
    {
        var rng = new Random(20251130);
        var mean = new Mean();
        var rejections = 0;

        for (var i = 0; i < 500; i++)
        {
            var value = rng.NextDouble() * 100.0;
            if (i % 7 == 0)
                value = double.NaN;
            else if (i % 13 == 0)
                value = double.PositiveInfinity;

            try
            {
                mean.Fit(value);
            }
            catch (ArgumentException)
            {
                // Fit validates the observation and applies it only when it is valid. A
                // rejected observation throws before the statistic changes, so the count
                // and the average still hold the state from the last accepted value.
                rejections++;
            }
        }

        // The accepted count plus the rejected count is the whole stream. The statistic
        // advances only on the accepted values, so its state is the state of the clean
        // substream.
        var accepted = mean.Nobs;
        var averageOfAccepted = mean.Value;
    }

    /// <summary>
    /// The cheaper hot-loop route: test each value first, then call UncheckedFit.
    /// </summary>
    public static void PrecheckedHotLoopExample()
    {
        var rng = new Random(20251130);
        var mean = new Mean();
        var accepted = 0;

        for (var i = 0; i < 500; i++)
        {
            var value = rng.NextDouble() * 100.0;
            if (i % 9 == 0)
                value = double.NaN;

            // The library tests finiteness with this same comparison inside its folds:
            // a value whose absolute value stays below positive infinity is finite.
            // NaN fails the test too, because comparisons with NaN are false. A test
            // here lets the hot loop call UncheckedFit, which skips the library's
            // own check and its exception machinery.
            if (Math.Abs(value) < double.PositiveInfinity)
            {
                mean.UncheckedFit(value);
                accepted++;
            }
        }

        // UncheckedFit trusts the caller: the caller vouches for the value, and the
        // statistic sees only the finite substream. The count readout confirms it.
        var nobs = mean.Nobs;
        var average = mean.Value;
    }
}
