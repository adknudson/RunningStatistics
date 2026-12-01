using System;

namespace RunningStatistics.Tests.Gamma;

public partial class TestGamma()
    : AbstractRunningStatsTest<double, RunningStatistics.Gamma>(
        () => Math.Exp(PropertyHelpers.NextNormal()),
        () => new RunningStatistics.Gamma());
