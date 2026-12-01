using System;

namespace RunningStatistics.Tests.GeometricMean;

public partial class TestGeometricMean() 
    : AbstractRunningStatsTest<double, RunningStatistics.GeometricMean>(
        () => Random.Shared.NextDouble(),
        () => new RunningStatistics.GeometricMean());
