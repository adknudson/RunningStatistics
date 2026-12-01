using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.WeightedMovingAverage;

public partial class TestWeightedMovingAverage()
    : AbstractRunningStatsTest<double, RunningStatistics.WeightedMovingAverage>(
        () => Random.Shared.NextDouble(),
        () => new RunningStatistics.WeightedMovingAverage(5))
{
    [Fact]
    public void Gate_WeightedMovingAverage_CtorValidatesWindow()
    {
        // A window of zero holds nothing to average, and a negative window is
        // a caller error.
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.WeightedMovingAverage(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.WeightedMovingAverage(-3));

        // A window of one is legal and reads the latest observation.
        var latest = new RunningStatistics.WeightedMovingAverage(1);
        latest.Fit(2.0);
        latest.Fit(3.0);
        Assert.Equal(3.0, latest.Value);

        // The default stores its size; the window starts empty.
        var defaulted = new RunningStatistics.WeightedMovingAverage();
        Assert.Equal(10, defaulted.WindowSize);
        Assert.Equal(0, defaulted.Nobs);
        Assert.Equal(0, CountOf(defaulted.Window));
        Assert.Equal(double.NaN, defaulted.Value);
    }

    private static int CountOf(IEnumerable<double> values)
    {
        var count = 0;
        foreach (var _ in values) count++;
        return count;
    }
}
