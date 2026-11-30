namespace RunningStatistics.Examples.CommonInterface;

/// <summary>
/// Shows how statistics join and copy. The typed Merge on a concrete class checks its partner
/// at compile time, while UnsafeMerge on the interface layers runtime-casts and throws an
/// InvalidCastException on a mismatch. The examples also contrast CloneEmpty, Clone, and Reset.
/// </summary>
public static class MergingAndCloning
{
    /// <summary>
    /// Merges two means through the typed Merge on the concrete class.
    /// </summary>
    public static void TypedMergeExample()
    {
        var first = new Mean();
        first.Fit(2.0);

        var second = new Mean();
        second.Fit(8.0, 3);

        // The concrete class names its own type in the Merge parameter, so the compiler checks
        // the pair before the program runs. Passing another Mean compiles, and passing a Moments
        // to this Mean would be a compile error. A wrong partner therefore never reaches runtime.
        first.Merge(second);
        var mergedNobs = first.Nobs;
        var mergedValue = first.Value;
    }

    /// <summary>
    /// Merges through the interface layer with UnsafeMerge.
    /// </summary>
    public static void InterfaceMergeExample()
    {
        IRunningStatistic<double> first = new Mean();
        first.Fit(2.0);

        IRunningStatistic<double> second = new Mean();
        second.Fit(8.0, 3);

        // A variable typed as the interface has no Merge member. Merge lives on the strongest
        // interface layer, IRunningStatistic<TObs, TSelf>, which also names the concrete type.
        // That layer is not the static type here. UnsafeMerge is the route this layer
        // offers: it runtime-casts the other statistic to the concrete type of this one and
        // merges on success.
        first.UnsafeMerge(second);

        // The interface layer carries Nobs only, so this is the whole readout a caller through
        // the interface gets. To read the average, the caller must cast back to the concrete
        // type, which gives the static type the Merge member needs again.
        var mergedNobs = first.Nobs;
        var mergedValue = ((Mean)first).Value;
    }

    /// <summary>
    /// Shows the runtime cast failure when the two concrete types differ.
    /// </summary>
    public static void UnsafeMergeMismatchExample()
    {
        IRunningStatistic<double> mean = new Mean();
        mean.Fit(2.0);

        IRunningStatistic<double> moments = new Moments();
        moments.Fit(4.0);
        moments.Fit(6.0);

        // Both sides read as IRunningStatistic<double>, so the call compiles: the interface
        // cannot tell the two concrete types apart. The runtime cast inside UnsafeMerge then
        // finds that a Moments is not a Mean and throws an InvalidCastException. The typed
        // Merge would have refused this pair at compile time instead.
        try
        {
            mean.UnsafeMerge(moments);
        }
        catch (InvalidCastException)
        {
            // The mismatch is the price of working through the plain interface layer.
        }
    }

    /// <summary>
    /// Contrasts CloneEmpty, Clone, and Reset.
    /// </summary>
    public static void CloneEmptyCloneAndResetExample()
    {
        var moments = new Moments();
        moments.Fit(1.0, 2);
        moments.Fit(9.0);

        // CloneEmpty builds a statistic with the same parameters but zero observations, so
        // none of this one's data carries over. The batch fit route uses this copy as the
        // working state it folds into before it merges.
        var blank = moments.CloneEmpty();
        var blankNobs = blank.Nobs;

        // Clone makes a deep copy of the whole state, so the copy reads like the original. The
        // default Clone starts from a CloneEmpty copy and merges this statistic into it. Clone
        // is therefore only as correct as those two members.
        var copy = moments.Clone();
        var copyNobs = copy.Nobs;
        var copyMean = copy.Mean;
        var copyVariance = copy.Variance;

        // Reset clears this statistic in place and returns nothing. The copy above still holds
        // the old data, so a reset is not a way to empty a copy. The statistic then reads
        // exactly like a fresh one.
        moments.Reset();
        var nobsAfterReset = moments.Nobs;
        var meanAfterReset = moments.Mean;
    }
}
