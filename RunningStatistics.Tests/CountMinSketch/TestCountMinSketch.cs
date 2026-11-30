using System;
using Xunit;

namespace RunningStatistics.Tests.CountMinSketch;

public partial class TestCountMinSketch()
    : AbstractRunningStatsTest<double, RunningStatistics.CountMinSketch<double>>(
        () => Random.Shared.NextDouble(),
        () => new RunningStatistics.CountMinSketch<double>());
