using System;
using Xunit;

namespace RunningStatistics.Tests.BoundedHistogram;

public partial class TestBoundedHistogram()
    : AbstractRunningStatsTest<double, RunningStatistics.BoundedHistogram>(
        () => Random.Shared.NextDouble(),
        () => new RunningStatistics.BoundedHistogram(64))
{
    [Fact]
    public void Gate_BoundedHistogram_CtorValidatesCap()
    {
        // A cap of zero would hold no bin for the first observation, so the
        // constructor must refuse it before any state exists.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.BoundedHistogram(0));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.BoundedHistogram(-1));

        var empty = new RunningStatistics.BoundedHistogram();
        Assert.Equal(0, empty.Nobs);
        Assert.Equal(0, empty.NumBins);
        Assert.Equal(1000, empty.MaxBins);

        // The default cap is documented as OnlineStats.jl's default, 1000.
        var capped = new RunningStatistics.BoundedHistogram(7);
        Assert.Equal(7, capped.MaxBins);
    }
}
