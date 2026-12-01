using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.ExpandingHistogram;

public partial class TestExpandingHistogram()
    : AbstractRunningStatsTest<double, RunningStatistics.ExpandingHistogram>(
        () => Random.Shared.NextDouble(),
        () => new RunningStatistics.ExpandingHistogram([0.0, 0.5, 1.0, 1.5]))
{
    [Fact]
    public void Gate_ExpandingHistogram_CtorValidatesEdgesAndCap()
    {
        // Fewer than two edges define no grid.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.ExpandingHistogram([1.0]));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.ExpandingHistogram([]));
        Assert.Throws<ArgumentNullException>(
            () => new RunningStatistics.ExpandingHistogram(null!));

        // NaN and infinite edges: every edge anchors a finite cell of a finite
        // grid, and the constructor rejects them by name.
        Assert.Throws<ArgumentException>(
            () => new RunningStatistics.ExpandingHistogram([0.0, 0.5, double.NaN, 2.0]));
        Assert.Throws<ArgumentException>(
            () => new RunningStatistics.ExpandingHistogram([0.0, 0.5, 1.0, double.PositiveInfinity]));

        // Not strictly increasing.
        Assert.Throws<ArgumentException>(
            () => new RunningStatistics.ExpandingHistogram([1.0, 0.5, 0.0]));
        Assert.Throws<ArgumentException>(
            () => new RunningStatistics.ExpandingHistogram([0.0, 1.0, 1.0, 2.0]));

        // Not evenly spaced: the class keeps one fixed-width grid, so the first
        // gap is the width and every later gap must equal it.
        Assert.Throws<ArgumentException>(
            () => new RunningStatistics.ExpandingHistogram([0.0, 0.5, 1.0, 2.0]));

        // The cap guard: below 2 the grid could never hold a cell; below the
        // starting bin count the constructor's own edges are already too wide.
        Assert.Throws<ArgumentException>(
            () => new RunningStatistics.ExpandingHistogram([0.0, 1.0], 1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.ExpandingHistogram([0.0, 1.0, 2.0, 3.0], 2));

        // A width convenience: an even bin count centers the grid on zero.
        var centered = new RunningStatistics.ExpandingHistogram(4);
        Assert.Equal(4, centered.NumBins);
        Assert.Equal(1.0, centered.Width);
        Assert.True(EdgesMatch(centered, new[] { -2.0, -1.0, 0.0, 1.0, 2.0 }),
                    "the width convenience mis-centered its grid");

        // A width that cannot describe a cell is a caller error.
        Assert.Throws<ArgumentException>(
            () => new RunningStatistics.ExpandingHistogram(4, 0.0));
        Assert.Throws<ArgumentException>(
            () => new RunningStatistics.ExpandingHistogram(4, -1.0));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new RunningStatistics.ExpandingHistogram(1));
    }

    private static List<double> EdgesOf(RunningStatistics.ExpandingHistogram h)
    {
        var es = new List<double>();
        foreach (var edge in h.Edges)
        {
            es.Add(edge);
        }

        return es;
    }

    private static bool EdgesMatch(RunningStatistics.ExpandingHistogram h, IEnumerable<double> expected)
    {
        var actual = EdgesOf(h);
        var want = new List<double>(expected);
        if (actual.Count != want.Count) return false;
        for (var i = 0; i < actual.Count; i++)
        {
            if (actual[i] != want[i]) return false;
        }

        return true;
    }
}
