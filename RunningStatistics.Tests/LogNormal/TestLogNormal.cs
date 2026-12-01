using System;

namespace RunningStatistics.Tests.LogNormal;

public partial class TestLogNormal() 
    : AbstractRunningStatsTest<double, RunningStatistics.LogNormal>(
        () => Math.Exp(PropertyHelpers.NextNormal()),
        () => new RunningStatistics.LogNormal());
