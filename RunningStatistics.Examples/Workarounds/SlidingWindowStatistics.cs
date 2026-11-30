namespace RunningStatistics.Examples.Workarounds;

/// <summary>
/// Keeps statistics over a trailing window of a stream instead of over the whole stream.
/// The mean route uses a ring buffer and a running total, so the memory stays at the
/// window size and every step costs one add and one subtract. The variance route explains
/// why the same trick does not give an exact trailing-window variance from constant state,
/// and points at the decay file for the approximate route.
/// </summary>
public static class SlidingWindowStatistics
{
    /// <summary>
    /// Streams a seeded stream and keeps the mean of the last windowSize observations with
    /// a ring buffer and a running total.
    /// </summary>
    public static void TrailingWindowMeanExample()
    {
        var rng = new Random(20251130);
        var windowSize = 16;

        // The ring holds the window itself. Its size never changes while the stream
        // runs, so the memory stays at the window size.
        var window = new double[windowSize];
        var total = 0.0;
        var pos = 0;
        var filled = 0;

        for (var i = 0; i < 400; i++)
        {
            var value = rng.NextDouble() * 100.0;

            // The slot at pos holds the oldest observation once the ring has gone
            // around, so the code drops that slot before the new observation takes its
            // place. One subtract and one add move the total across the step.
            total -= window[pos];
            window[pos] = value;
            total += value;

            // The cursor walks the ring and wraps past the end.
            pos++;
            if (pos == windowSize)
                pos = 0;

            // Before the first full round, the slots past the filled count still hold
            // zeros, so the divisor counts only the observations inside the window.
            if (filled < windowSize)
                filled++;
        }

        // The window mean costs one division. The running total picks up small
        // rounding drift over a long chain of add-and-subtract pairs, so the exact
        // rescan below answers when that drift matters.
        var windowMean = total / filled;

        var rescan = 0.0;
        for (var j = 0; j < filled; j++)
        {
            rescan += window[j];
        }
        var exactWindowMean = rescan / filled;
    }

    /// <summary>
    /// Computes the exact variance of a trailing window and states why the window has to
    /// stay in memory for that route.
    /// </summary>
    public static void TrailingWindowVarianceExample()
    {
        // A trailing-window variance cannot drop the oldest observation from the O(1)
        // state of the library's Variance. That state is a count, a mean and a squared-
        // deviation sum, and all of them are blends of every observation fitted.
        // To undo one observation, the code must re-derive the mean and the sum from
        // those blends. That re-derivation is not the exact inverse of the blend. Each
        // add-and-drop pair on the same state leaves rounding error behind, and the
        // error grows with the number of steps. The exact answer therefore needs the
        // window itself and O(window) memory. The two passes below are that answer.
        // For a constant-memory route that trades exactness for speed, see the sibling
        // example file ExponentiallyDecayedMean.

        var rng = new Random(20251130);
        var windowSize = 16;
        var window = new double[windowSize];
        var pos = 0;
        var filled = 0;

        // The ring keeps the window. The code reads back only the newest windowSize
        // observations.
        for (var i = 0; i < 400; i++)
        {
            var value = rng.NextDouble() * 100.0;
            window[pos] = value;
            pos++;
            if (pos == windowSize)
                pos = 0;
            if (filled < windowSize)
                filled++;
        }

        // First pass: the window mean. Only the filled slots belong to the window
        // before the first full round.
        var total = 0.0;
        for (var j = 0; j < filled; j++)
        {
            total += window[j];
        }
        var mean = total / filled;

        // Second pass: the squared deviations about the mean.
        var spread = 0.0;
        for (var j = 0; j < filled; j++)
        {
            var delta = window[j] - mean;
            spread += delta * delta;
        }

        // The unbiased sample variance of the window. A window below two observations
        // has no sample variance, so the readout stays undefined instead of throwing.
        var windowVariance = filled < 2 ? double.NaN : spread / (filled - 1);
    }
}
