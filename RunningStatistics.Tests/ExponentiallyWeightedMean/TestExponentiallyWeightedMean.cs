using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.ExponentiallyWeightedMean;

public partial class TestExponentiallyWeightedMean()
    : AbstractRunningStatsTest<double, RunningStatistics.ExponentiallyWeightedMean>(
        () => Random.Shared.NextDouble(),
        () => new RunningStatistics.ExponentiallyWeightedMean(0.25))
{
    [Fact]
    public void Gate_ExponentiallyWeightedMean_CtorValidatesAlpha()
    {
        // The domain is the open interval (0, 1): the endpoints are caller
        // errors, and so are numbers off either side. NaN fails the interval
        // too, and so does infinity.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.ExponentiallyWeightedMean(0.0));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.ExponentiallyWeightedMean(1.0));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.ExponentiallyWeightedMean(-0.5));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.ExponentiallyWeightedMean(2.0));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.ExponentiallyWeightedMean(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.ExponentiallyWeightedMean(double.NaN));

        // The default and valid factors store what they are given.
        Assert.Equal(0.1, new RunningStatistics.ExponentiallyWeightedMean().Alpha);
        var quick = new RunningStatistics.ExponentiallyWeightedMean(0.9);
        Assert.Equal(0.9, quick.Alpha);
        Assert.Equal(double.NaN, quick.Value);
    }
}
