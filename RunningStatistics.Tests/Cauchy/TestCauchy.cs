using System;

namespace RunningStatistics.Tests.Cauchy;

public partial class TestCauchy()
    : AbstractRunningStatsTest<double, RunningStatistics.Cauchy>(
        () => Random.Shared.NextDouble(),
        () => new RunningStatistics.Cauchy());
