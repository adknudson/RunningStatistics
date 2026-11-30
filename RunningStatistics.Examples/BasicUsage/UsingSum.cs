using RunningStatistics.Examples.Extras;

namespace RunningStatistics.Examples.BasicUsage;

/// <summary>
/// Shows the Sum statistic for doubles and for other observation types. Covers the compensated
/// accumulation of the double sum, the typed sums, the average extension for INumberBase types,
/// and the overflow hazard of a narrow observation type.
/// </summary>
public static class UsingSum
{
    /// <summary>
    /// Accumulates many small decimals in a double sum and reads the compensated total.
    /// </summary>
    public static void SumDoublesExample()
    {
        var sum = new Sum();

        // Each addition loses bits when a term is tiny against the running total. The double
        // sum keeps a Neuma correction beside its total, and that correction collects the
        // lost bits. The readout therefore stays close to the two-pass total of the same
        // data, while a plain accumulation drifts after thousands of terms.
        for (var i = 0; i < 10000; i++) sum.Fit(0.1);

        var total = sum.Value;
        var nobs = sum.Nobs;

        // The double sum divides its compensated total by the count, so the mean keeps the
        // fraction without a widening cast. An empty sum hands back NaN.
        var mean = sum.Mean;
    }

    /// <summary>
    /// Sums int, long and decimal observations and reads their averages.
    /// </summary>
    public static void TypedSumsExample()
    {
        var iSum = new Sum<int>();
        iSum.Fit(7);
        iSum.Fit(10, 2);

        var lSum = new Sum<long>();
        lSum.Fit(20000000000L);

        var mSum = new Sum<decimal>();
        mSum.Fit((decimal)0.25);
        mSum.Fit((decimal)0.75, 3);

        // The typed sums keep exact arithmetic for their own type: no correction and no
        // rounding. int and long addition stays exact while the total stays inside the range
        // of the type. decimal keeps every digit exactly and its range is far wider than the
        // range of int.
        var iTotal = iSum.Value;
        var lTotal = lSum.Value;
        var mTotal = mSum.Value;

        // The average extension covers only observation types that implement INumberBase. int,
        // long and decimal do, so they get an average. The averages for int and long widen the
        // total to a double, which keeps the fraction. The decimal average stays in decimal.
        var iMean = iSum.Mean;
        var lMean = lSum.Mean;
        var mMean = mSum.Mean;

        // MyNum does not implement INumberBase, so it gets no average. It declares the
        // single operator interfaces instead. The caller writes its own arithmetic, and
        // MyNum divides by a long.
        var xSum = new Sum<MyNum>();
        var xMean = xSum.Value / xSum.Nobs;
    }

    /// <summary>
    /// Points out the overflow hazard of a sum of ints. The example carries no runtime check.
    /// </summary>
    public static void IntOverflowHazardExample()
    {
        var iSum = new Sum<int>();
        iSum.Fit(int.MaxValue);
        iSum.Fit(1);

        // The class guards only the observation count with a checked add, so a count that
        // passes the long limit throws. The value addition carries no such guard. An int total
        // that passes the range of int reads back wrong, and the class reports nothing. A
        // caller must keep sums of large ints inside the range of int, or choose a wider
        // observation type such as long.
        var total = iSum.Value;
        var nobs = iSum.Nobs;
    }
}
