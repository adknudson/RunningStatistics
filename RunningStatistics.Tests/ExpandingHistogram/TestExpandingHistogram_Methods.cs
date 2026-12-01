using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace RunningStatistics.Tests.ExpandingHistogram;

public partial class TestExpandingHistogram
{
    // Correctness gates for ExpandingHistogram (issue #48). Seeded PropertyHelpers
    // streams build every dataset, so a red fact reproduces exactly. The exact
    // identities — fixed width, contiguous lattice, mass conservation, minimal
    // expansion, bitwise agreement with a two-pass grid reference, bitwise route
    // and merge equalities, the cap guard leaving state alone — are asserted as
    // equalities on integers or bitwise doubles; there are no approximate
    // readouts here to band.

    private static List<long> CountsOf(RunningStatistics.ExpandingHistogram h)
    {
        var ns = new List<long>();
        foreach (var bin in h.Bins)
        {
            ns.Add(bin.Nobs);
        }

        return ns;
    }

    private static long SumCounts(RunningStatistics.ExpandingHistogram h)
    {
        var total = 0L;
        foreach (var bin in h.Bins)
        {
            total += bin.Nobs;
        }

        return total;
    }

    private static long CountSumOf(RunningStatistics.Histogram hist)
    {
        var total = 0L;
        foreach (var bin in hist.Bins)
        {
            total += bin.Nobs;
        }

        return total;
    }

    private static List<long> CountsOf(RunningStatistics.Histogram hist)
    {
        var ns = new List<long>();
        foreach (var bin in hist.Bins)
        {
            ns.Add(bin.Nobs);
        }

        return ns;
    }

    // The class's own placement rule, run against nothing but the grid: the cell
    // index is floor((v - origin) / width), snapped against the grid edges so the
    // left-closed rule EdgeAt(k) <= v < EdgeAt(k + 1) holds. The gates' seeded
    // data never sits exactly on a cell's top edge, so this plain grid rule and
    // the sketch's closed-outer-edge rule agree; the closed-edge fact tests the
    // boundary convention on its own, hand-built data.
    private static long CellOf(double v, double origin, double width)
    {
        var k = (long)Math.Floor((v - origin) / width);
        while (origin + (double)k * width > v) k--;
        while (origin + (double)(k + 1) * width <= v) k++;
        return k;
    }

    [Fact]
    public void Gate_ExpandingHistogram_ExpansionKeepsWidthAndContiguousGrid()
    {
        var streams = new[]
        {
            PropertyHelpers.NormalSamples(200, 0.0, 7.0, 4801),
            PropertyHelpers.OffsetSpread(150, -800.0, 5.0, 4802),
            PropertyHelpers.KappaStream(120, 1e4, 4803),
            PropertyHelpers.Constant(80, 37.0)
        };

        foreach (var xs in streams)
        {
            var stat = new RunningStatistics.ExpandingHistogram([-10.0, -5.0, 0.0, 5.0, 10.0]);
            foreach (var x in xs)
            {
                stat.Fit(x);
                Assert.True(stat.Width == 5.0, "the width drifted mid-stream");

                var edges = EdgesOf(stat);
                Assert.True(stat.NumBins == edges.Count - 1, "bins and edges desynced");
                Assert.True(stat.NumBins >= 4, "expansion removed cells");

                // The whole run still sits on the constructor's lattice: the
                // lowest live edge is the origin plus a whole number of widths.
                var shift = (edges[0] - -10.0) / 5.0;
                Assert.True(shift == Math.Round(shift) && Math.Abs(shift) < 1e9,
                            $"the grid slid off its lattice: shift {shift}");

                for (var i = 1; i < edges.Count; i++)
                {
                    Assert.True(edges[i - 1] < edges[i], "edges must strictly increase");
                    Assert.True(edges[i] - edges[i - 1] == 5.0,
                                $"a gap opened or widened between edges {i - 1} and {i}");
                }
            }
        }
    }

    [Fact]
    public void Gate_ExpandingHistogram_MassNeverLostOnEveryRoute()
    {
        var xs = PropertyHelpers.NormalSamples(240, 3.0, 4.0, 4804);

        var fitStat = new RunningStatistics.ExpandingHistogram([-2.0, -1.0, 0.0, 1.0, 2.0]);
        foreach (var x in xs)
        {
            fitStat.Fit(x);
            Assert.True(fitStat.Nobs == SumCounts(fitStat), "fit route mass identity mid-stream");
        }

        var weighted = new RunningStatistics.ExpandingHistogram([-2.0, -1.0, 0.0, 1.0, 2.0]);
        foreach (var x in xs)
        {
            weighted.Fit(x, 4);
            Assert.True(weighted.Nobs == SumCounts(weighted), "weighted route mass identity mid-stream");
        }

        var batched = new RunningStatistics.ExpandingHistogram([-2.0, -1.0, 0.0, 1.0, 2.0]);
        batched.Fit(xs);
        Assert.True(batched.Nobs == SumCounts(batched), "batch route mass identity");

        var pairs = new List<KeyValuePair<double, long>>();
        foreach (var x in xs)
        {
            pairs.Add(new(x, 2L));
        }

        var paired = new RunningStatistics.ExpandingHistogram([-2.0, -1.0, 0.0, 1.0, 2.0]);
        paired.Fit(pairs);
        Assert.True(paired.Nobs == SumCounts(paired), "pair batch mass identity");

        // Chunked merge route: three aligned sketches merged one into the other.
        var total = new RunningStatistics.ExpandingHistogram([-2.0, -1.0, 0.0, 1.0, 2.0]);
        var third = xs.Count / 3;
        for (var c = 0; c < 3; c++)
        {
            var chunk = new RunningStatistics.ExpandingHistogram([-2.0, -1.0, 0.0, 1.0, 2.0]);
            foreach (var x in xs.Skip(c * third).Take(c == 2 ? xs.Count - 2 * third : third))
            {
                chunk.Fit(x);
            }

            total.Merge(chunk);
            Assert.True(total.Nobs == SumCounts(total), "merge route mass identity");
        }

        // The approximate route: a foreign width replays at midpoints, and a
        // second pass of the same source keeps the identities too.
        var foreign = new RunningStatistics.ExpandingHistogram([-2.0, -1.5, -1.0, -0.5, 0.0]);
        foreach (var x in xs.Take(60))
        {
            foreign.Fit(x);
        }

        total.InexactMerge(foreign);
        Assert.True(total.Nobs == SumCounts(total), "inexact merge mass identity");
        total.InexactMerge(foreign);
        Assert.True(total.Nobs == SumCounts(total), "second inexact merge mass identity");

        fitStat.Reset();
        Assert.True(0 == SumCounts(fitStat), "reset left mass behind");
    }

    [Fact]
    public void Gate_ExpandingHistogram_NoExpansionForDataInsideInitialEdges()
    {
        // Data that stays inside the constructor's edges must never add a bin,
        // and must agree with a plain Histogram on those same edges, bitwise
        // bin for bin (Histogram's leftClosed/endsClosed defaults are the
        // convention this class fixes).
        var xs = PropertyHelpers.UniformUnit(300, 4810);
        List<double> edges = [0.0, 0.25, 0.5, 0.75, 1.0];
        var expanding = new RunningStatistics.ExpandingHistogram(edges);
        var plain = new RunningStatistics.Histogram(edges);

        foreach (var x in xs)
        {
            expanding.Fit(x);
            plain.Fit(x);
            Assert.True(expanding.NumBins == 4, "a bin was added although every fit stayed inside");
        }

        Assert.True(expanding.Width == 0.25, "width desynced from the constructor edges");
        Assert.True(expanding.Edges.SequenceEqual(edges), "edges changed with no expansion");
        Assert.True(expanding.Nobs == plain.Nobs, "observation counts diverged");
        Assert.True(CountsOf(expanding).SequenceEqual(CountsOf(plain)),
                    "bin counts diverge from Histogram on the same edges");
        Assert.True(expanding.Nobs == SumCounts(expanding), "mass identity after the no-expansion stream");
        var (lower, upper) = plain.OutOfBoundsCounts;
        Assert.True(lower == 0 && upper == 0, "Histogram saw out-of-bounds data this stream should not have");
    }

    [Fact]
    public void Gate_ExpandingHistogram_MinimalExpansion()
    {
        var xs = PropertyHelpers.NormalSamples(160, 0.0, 25.0, 4811)
                      .Concat(PropertyHelpers.OffsetSpread(60, -1500.0, 7.0, 4812)).ToList();

        var stat = new RunningStatistics.ExpandingHistogram([-10.0, -5.0, 0.0, 5.0, 10.0]);
        foreach (var x in xs)
        {
            stat.Fit(x);
        }

        var origin = -10.0;
        var width = 5.0;
        var kmin = long.MaxValue;
        var kmax = long.MinValue;
        foreach (var x in xs)
        {
            var k = CellOf(x, origin, width);
            kmin = Math.Min(kmin, k);
            kmax = Math.Max(kmax, k);
        }

        // The live span is the union of the constructor's own cells (grid
        // indices 0 through 3) and the cells the data fell in.
        kmin = Math.Min(kmin, 0L);
        kmax = Math.Max(kmax, 3L);

        var edges = EdgesOf(stat);
        Assert.True(stat.NumBins == kmax - kmin + 1,
                    $"bin count {stat.NumBins} is not the span the data needs, {kmax - kmin + 1} cells");
        Assert.True(edges[0] == origin + (double)kmin * width,
                    "the lowest live edge is not the lowest cell the data needs");
        Assert.True(edges[edges.Count - 1] == origin + (double)(kmax + 1) * width,
                    "the highest live edge is not the highest cell the data needs");

        var dataMin = xs.Min();
        var dataMax = xs.Max();
        Assert.True(edges[0] <= dataMin && dataMax <= edges[edges.Count - 1],
                    "the live edges do not cover the stream");
        if (kmin < 0)
        {
            Assert.True(edges[0] <= dataMin && dataMin < edges[0] + width,
                        "the lowest cell does not hug the stream's minimum");
        }

        if (kmax > 3)
        {
            Assert.True(edges[edges.Count - 1] >= dataMax && dataMax > edges[edges.Count - 1] - width,
                        "the highest cell does not hug the stream's maximum");
        }
    }

    [Fact]
    public void Gate_ExpandingHistogram_BinMassMatchesTwoPassGrid()
    {
        var cases = new List<(List<double>, List<double>)>
        {
            ([-10.0, -5.0, 0.0, 5.0, 10.0], PropertyHelpers.NormalSamples(200, 0.0, 7.0, 4801)),
            ([-2.0, -1.5, -1.0], PropertyHelpers.OffsetSpread(140, -40.0, 0.5, 4805)),
            ([0.0, 0.5, 1.0], PropertyHelpers.Constant(40, 1.25).Concat(PropertyHelpers.Constant(40, 0.25)).ToList()),
            ([100.0, 120.0, 140.0], PropertyHelpers.KappaStream(150, 1e3, 4806))
        };

        foreach (var (edges, xs) in cases)
        {
            var origin = edges[0];
            var width = edges[1] - edges[0];

            // Two passes: first find the covering span, then fill one count per
            // covered cell, anchored by the cell index.
            var kmin = long.MaxValue;
            var kmax = long.MinValue;
            foreach (var x in xs)
            {
                var k = CellOf(x, origin, width);
                kmin = Math.Min(kmin, k);
                kmax = Math.Max(kmax, k);
            }

            // The sketch never drops the constructor's cells, so the reference
            // takes their union with the cells the data fell in as well.
            kmin = Math.Min(kmin, 0L);
            kmax = Math.Max(kmax, (long)edges.Count - 2L);

            var expected = new List<long>(new long[(int)(kmax - kmin + 1)]);
            foreach (var x in xs)
            {
                expected[(int)(CellOf(x, origin, width) - kmin)]++;
            }

            var stat = new RunningStatistics.ExpandingHistogram(edges);
            foreach (var x in xs)
            {
                stat.Fit(x);
            }

            Assert.True(stat.Width == width, "reference width and sketch width disagree");
            Assert.True(stat.NumBins == expected.Count, "sketch bin count off the two-pass span");
            Assert.True(CountsOf(stat).SequenceEqual(expected),
                        "bin mass does not match the two-pass grid anchor-for-anchor");
            var actualEdges = EdgesOf(stat);
            for (var i = 0; i < actualEdges.Count; i++)
            {
                Assert.True(actualEdges[i] == origin + (double)(kmin + i) * width,
                            $"edge {i} drifted from the grid anchor");
            }
        }
    }

    [Fact]
    public void Gate_ExpandingHistogram_WeightedFitBitwiseEqualsLoop()
    {
        var xs = PropertyHelpers.NormalSamples(25, 4.0, 30.0, 4813);

        var loop = new RunningStatistics.ExpandingHistogram([-4.0, -3.0, -2.0, -1.0, 0.0, 1.0, 2.0, 3.0, 4.0]);
        var weighted = new RunningStatistics.ExpandingHistogram([-4.0, -3.0, -2.0, -1.0, 0.0, 1.0, 2.0, 3.0, 4.0]);
        foreach (var x in xs)
        {
            for (var i = 0; i < 3; i++)
            {
                loop.Fit(x);
            }

            weighted.Fit(x, 3);
        }

        Assert.True(CountsOf(loop).SequenceEqual(CountsOf(weighted)),
                    "weighted counts differ from the single-fit loop");
        Assert.True(EdgesOf(loop).SequenceEqual(EdgesOf(weighted)),
                    "weighted expansion differs from the single-fit loop");
        Assert.True(loop.Nobs == weighted.Nobs, "weighted and loop observation counts diverged");
    }

    [Fact]
    public void Gate_ExpandingHistogram_BatchEqualsLoopBitwise()
    {
        var xs = PropertyHelpers.NormalSamples(90, -6.0, 22.0, 4814);

        var loop = new RunningStatistics.ExpandingHistogram([-4.0, -3.0, -2.0, -1.0, 0.0, 1.0, 2.0, 3.0, 4.0]);
        foreach (var x in xs)
        {
            loop.Fit(x);
        }

        var batch = new RunningStatistics.ExpandingHistogram([-4.0, -3.0, -2.0, -1.0, 0.0, 1.0, 2.0, 3.0, 4.0]);
        batch.Fit(xs);
        Assert.True(CountsOf(batch).SequenceEqual(CountsOf(loop)), "batch counts differ from the loop");
        Assert.True(EdgesOf(batch).SequenceEqual(EdgesOf(loop)), "batch expansion differs from the loop");

        var pairs = new List<KeyValuePair<double, long>>();
        foreach (var x in xs)
        {
            pairs.Add(new(x, 1L));
        }

        var paired = new RunningStatistics.ExpandingHistogram([-4.0, -3.0, -2.0, -1.0, 0.0, 1.0, 2.0, 3.0, 4.0]);
        paired.Fit(pairs);
        Assert.True(CountsOf(paired).SequenceEqual(CountsOf(loop)), "pair batch counts differ from the loop");
    }

    [Fact]
    public void Gate_ExpandingHistogram_ClosedOuterEdgeKeepsBoundaryValue()
    {
        var stat = new RunningStatistics.ExpandingHistogram([0.0, 0.5, 1.0]);

        // Exactly on the outer edge: the closed right end keeps the value in
        // place instead of opening a new cell, like binindex(left = true,
        // closed = true) answers at the last edge.
        stat.Fit(1.0);
        Assert.True(stat.NumBins == 2, "fitting the outer edge opened a cell");
        Assert.True(CountsOf(stat).SequenceEqual(new[] { 0L, 1L }.ToList()), "outer edge mass in the wrong cell");

        // Interior edges go to the bin above: bins are left-closed.
        stat.Fit(0.5);
        Assert.True(CountsOf(stat).SequenceEqual(new[] { 0L, 2L }.ToList()), "interior edge landed in the wrong cell");
        Assert.True(stat.NumBins == 2, "an interior edge opened a cell");

        stat.Fit(0.0);
        Assert.True(CountsOf(stat).SequenceEqual(new[] { 1L, 2L }.ToList()), "the bottom edge missed the closed first cell");

        // Beyond the outer edge the live run stays contiguous: 1.5 lands in the
        // cell above the closed edge, so the cell covering [1.0, 1.5) is added
        // empty and 1.5 goes to the one above it, whose new outer edge closes.
        stat.Fit(1.5);
        Assert.True(stat.NumBins == 4, "beyond the outer edge no cell opened");
        Assert.True(EdgesOf(stat).SequenceEqual(new[] { 0.0, 0.5, 1.0, 1.5, 2.0 }.ToList()), "expansion edges wrong");
        Assert.True(CountsOf(stat).SequenceEqual(new[] { 1L, 2L, 0L, 1L }.ToList()), "mass after expansion in the wrong cells");

        var bins = stat.Bins.ToList();
        Assert.True(bins.Count == 4, "one bin per live cell");
        Assert.True(bins[0].Contains(0.0) && !bins[0].Contains(0.5), "first cell does not close on the left");
        Assert.True(bins[1].Contains(0.5) && !bins[1].Contains(1.0), "middle cell does not open on the right");
        Assert.True(!bins[2].Contains(1.5), "the cell below the outermost still opens on the right");
        Assert.True(bins[3].Contains(1.5) && bins[3].Contains(2.0), "outermost cell does not close on the outside");
        Assert.True(!bins[3].Contains(2.0 + 1e-12), "outermost cell closes wider than its edge");
    }

    [Fact]
    public void Gate_ExpandingHistogram_ExtremeLargeWidthStaysFiniteAndLight()
    {
        // Streams at 1e300 and -1e300 on a width of 1e298: only about two
        // hundred cells exist, so the grid arithmetic — anchor plus index
        // times width — has to stay exact and finite at extreme magnitudes,
        // without the class reaching for one-cell-per-unit allocation.
        var stat = new RunningStatistics.ExpandingHistogram([0.0, 1e298]);
        var stream = PropertyHelpers.Constant(20, 1e300)
                        .Concat(PropertyHelpers.Constant(20, -1e300))
                        .Concat(new[] { 5e297, -3e297, 9.9e299 }).ToList();
        foreach (var x in stream)
        {
            stat.Fit(x);
        }

        Assert.True(stat.Width == 1e298, "the width readout drifted at extreme magnitude");
        Assert.True(stat.Nobs == SumCounts(stat), "mass identity at extreme magnitude");
        Assert.True(stat.NumBins <= 400, "the extreme stream grew the grid beyond its few hundred cells");

        var edges = EdgesOf(stat);
        for (var i = 0; i < edges.Count; i++)
        {
            Assert.True(double.IsFinite(edges[i]), $"edge {i} left the finite doubles");
            if (i > 0)
            {
                Assert.True(edges[i - 1] < edges[i], $"edges stopped increasing at {i}");
            }
        }
    }

    [Fact]
    public void Gate_ExpandingHistogram_MemoryHazardGuardThrowsWithoutGrowing()
    {
        // The hazard: -1e-5 and 1e300 at width 1 would ask for astronomically
        // many cells. The guard must answer before any allocation, leaving the
        // sketch exactly alone.
        var stat = new RunningStatistics.ExpandingHistogram([0.0, 1.0], 1000);
        Assert.Throws<ArgumentException>(() => stat.Fit(1e300));
        Assert.True(stat.Nobs == 0 && stat.NumBins == 1, "the guard let the grid grow");
        Assert.True(EdgesOf(stat).SequenceEqual(new[] { 0.0, 1.0 }.ToList()), "the guard touched the edges");

        stat.Fit(-1e-5);
        Assert.True(stat.Nobs == 1 && stat.NumBins == 2, "one cell left of the anchor should cover this fit");
        Assert.True(EdgesOf(stat).SequenceEqual(new[] { -1.0, 0.0, 1.0 }.ToList()), "expansion on the left went wrong");
        Assert.True(CountsOf(stat).SequenceEqual(new[] { 1L, 0L }.ToList()), "left expansion put the mass in the wrong cell");

        Assert.Throws<ArgumentException>(() => stat.Fit(1e10));
        Assert.True(stat.Nobs == 1 && stat.NumBins == 2, "a refused fit changed the sketch");

        // The default cap refuses huge growth too, without any allocation.
        var defaultCap = new RunningStatistics.ExpandingHistogram([0.0, 1.0]);
        Assert.Throws<ArgumentException>(() => defaultCap.Fit(1e20));
        Assert.True(defaultCap.Nobs == 0 && defaultCap.NumBins == 1, "the default cap let the grid grow");
    }

    [Fact]
    public void Gate_ExpandingHistogram_ResetCloneAndReadouts()
    {
        var xs = PropertyHelpers.NormalSamples(70, 0.0, 12.0, 4815);
        var stat = new RunningStatistics.ExpandingHistogram([-4.0, -3.0, -2.0, -1.0, 0.0, 1.0, 2.0, 3.0, 4.0]);
        foreach (var x in xs)
        {
            stat.Fit(x);
        }

        var sourceCounts = CountsOf(stat);
        var sourceEdges = EdgesOf(stat);

        // A clone carries the source bitwise: same edges, same counts, same
        // Nobs; it is independent, so later fits move nothing of the source.
        var clone = stat.Clone();
        Assert.True(CountsOf(clone).SequenceEqual(sourceCounts), "clone lost the counts");
        Assert.True(EdgesOf(clone).SequenceEqual(sourceEdges), "clone lost the grid");
        Assert.True(stat.Nobs == clone.Nobs, "clone lost the observation count");

        // A fit the clone alone needs room for: far past the source's span but
        // still under the bin cap, so only the clone's grid moves.
        clone.Fit(500.0);
        Assert.True(CountsOf(stat).SequenceEqual(sourceCounts), "fitting the clone touched the source");
        Assert.True(EdgesOf(stat).SequenceEqual(sourceEdges), "fitting the clone touched the source grid");
        Assert.True(clone.Nobs == SumCounts(clone), "the clone holds its own mass");

        // Reset returns the fresh constructor's grid.
        stat.Reset();
        Assert.True(stat.Nobs == 0, "reset left a count");
        Assert.True(stat.NumBins == 8, "reset left expanded cells");
        Assert.True(SumCounts(stat) == 0, "reset left mass");
        Assert.True(stat.Width == 1.0, "reset must not move the fixed width");
    }

    [Fact]
    public void Gate_ExpandingHistogram_ExactMergeAnchoredByIndexAndUnionRange()
    {
        var xs = PropertyHelpers.NormalSamples(240, 0.0, 9.0, 4816);
        List<double> edges = [-6.0, -5.0, -4.0, -3.0, -2.0, -1.0];

        var replay = new RunningStatistics.ExpandingHistogram(edges);
        foreach (var x in xs)
        {
            replay.Fit(x);
        }

        var a = new RunningStatistics.ExpandingHistogram(edges);
        var b = new RunningStatistics.ExpandingHistogram(edges);
        var half = xs.Count / 2;
        foreach (var x in xs.Take(half))
        {
            a.Fit(x);
        }

        foreach (var x in xs.Skip(half))
        {
            b.Fit(x);
        }

        var merged = a.Clone();
        merged.Merge(b);

        Assert.True(CountsOf(merged).SequenceEqual(CountsOf(replay)),
                    "the exact merge is not the concatenated-stream replay");
        Assert.True(EdgesOf(merged).SequenceEqual(EdgesOf(replay)), "the merged grid differs from the replay's");
        Assert.True(merged.Nobs == a.Nobs + b.Nobs, "merge count identity");
        Assert.True(merged.Nobs == SumCounts(merged), "merged mass identity");

        // The merge expands to the union range: the extreme cells of both
        // sources survive even when one chunk never reached them.
        var aEdges = EdgesOf(a);
        var bEdges = EdgesOf(b);
        var mergedEdges = EdgesOf(merged);
        Assert.True(mergedEdges[0] == Math.Min(aEdges[0], bEdges[0]), "merge lost the lower extreme cell");
        Assert.True(mergedEdges[mergedEdges.Count - 1] ==
                    Math.Max(aEdges[aEdges.Count - 1], bEdges[bEdges.Count - 1]), "merge lost the upper extreme cell");

        // The aligned path through InexactMerge is the same exact merge.
        var viaInexact = a.Clone();
        viaInexact.InexactMerge(b);
        Assert.True(CountsOf(viaInexact).SequenceEqual(CountsOf(merged)), "aligned InexactMerge diverged from Merge");
    }

    [Fact]
    public void Gate_ExpandingHistogram_ExactMergeAssociativeAndCommutative()
    {
        List<double> edges = [-6.0, -5.0, -4.0, -3.0, -2.0, -1.0];
        var a = new RunningStatistics.ExpandingHistogram(edges);
        var b = new RunningStatistics.ExpandingHistogram(edges);
        var c = new RunningStatistics.ExpandingHistogram(edges);
        foreach (var x in PropertyHelpers.NormalSamples(30, -8.0, 5.0, 4817))
        {
            a.Fit(x);
        }

        foreach (var x in PropertyHelpers.NormalSamples(30, 9.0, 5.0, 4818))
        {
            b.Fit(x);
        }

        foreach (var x in PropertyHelpers.NormalSamples(30, 0.0, 14.0, 4819))
        {
            c.Fit(x);
        }

        var ab = a.Clone();
        ab.Merge(b);
        var ba = b.Clone();
        ba.Merge(a);
        Assert.True(CountsOf(ab).SequenceEqual(CountsOf(ba)), "exact merge is not commutative");
        Assert.True(EdgesOf(ab).SequenceEqual(EdgesOf(ba)), "exact merge grids are not commutative");

        var abc = ab.Clone();
        abc.Merge(c);
        var bc = b.Clone();
        bc.Merge(c);
        var a_bc = a.Clone();
        a_bc.Merge(bc);
        Assert.True(CountsOf(abc).SequenceEqual(CountsOf(a_bc)), "exact merge is not associative");
        Assert.True(EdgesOf(abc).SequenceEqual(EdgesOf(a_bc)), "exact merge grids are not associative");
        Assert.True(abc.Nobs == a_bc.Nobs, "association order changed the count");
        Assert.True(abc.Nobs == SumCounts(abc), "merged mass identity");
    }

    [Fact]
    public void Gate_ExpandingHistogram_MergeRejectsForeignGridsWithoutLeak()
    {
        var home = new RunningStatistics.ExpandingHistogram([-2.0, -1.0, 0.0]);
        foreach (var x in PropertyHelpers.NormalSamples(40, 0.0, 6.0, 4820))
        {
            home.Fit(x);
        }

        var homeCounts = CountsOf(home);
        var homeEdges = EdgesOf(home);

        // A different width cannot merge exactly.
        var foreignWidth = new RunningStatistics.ExpandingHistogram([-2.0, -1.5, -1.0, -0.5, 0.0]);
        foreach (var x in PropertyHelpers.NormalSamples(20, -1.0, 2.0, 4821))
        {
            foreignWidth.Fit(x);
        }

        var receiver = home.Clone();
        Assert.Throws<ArgumentException>(() => receiver.Merge(foreignWidth));
        Assert.True(receiver.Nobs == home.Nobs, "the rejected merge changed the count");
        Assert.True(CountsOf(receiver).SequenceEqual(homeCounts), "the rejected merge touched the counts");
        Assert.True(EdgesOf(receiver).SequenceEqual(homeEdges), "the rejected merge touched the grid");

        // Same width, shifted anchor: the class demands bitwise-equal anchors,
        // so a translated lattice also takes the opt-in route.
        var shiftedAnchor = new RunningStatistics.ExpandingHistogram([-3.0, -2.0, -1.0]);
        foreach (var x in PropertyHelpers.NormalSamples(20, -2.0, 2.0, 4822))
        {
            shiftedAnchor.Fit(x);
        }

        receiver = home.Clone();
        Assert.Throws<ArgumentException>(() => receiver.Merge(shiftedAnchor));
        Assert.True(CountsOf(receiver).SequenceEqual(homeCounts), "the anchor-shifted rejection touched the counts");

        receiver.InexactMerge(shiftedAnchor);
        Assert.True(receiver.Nobs == SumCounts(receiver), "midpoint replay kept the mass identity");

        // The cap rejection: both grids aligned, but their union cannot fit.
        var small = new RunningStatistics.ExpandingHistogram([0.0, 1.0], 30);
        small.Fit(20.0);
        var wide = new RunningStatistics.ExpandingHistogram([0.0, 1.0], 30);
        wide.Fit(-20.0);
        receiver = small.Clone();
        Assert.Throws<ArgumentException>(() => receiver.Merge(wide));
        Assert.True(receiver.Nobs == small.Nobs && receiver.NumBins == 21,
                    "the cap rejection changed the receiver");

        // Even the approximation cannot place the union under this cap, so the
        // guard throws before touching anything: there is no honest degrade for
        // a fixed-width grid that does not fit.
        Assert.Throws<ArgumentException>(() => receiver.InexactMerge(wide));
        Assert.True(receiver.Nobs == small.Nobs && receiver.NumBins == 21,
                    "the cap rejection changed the receiver, exact or approximate");
    }

    [Fact]
    public void Gate_ExpandingHistogram_InexactMergeMismatchedWidths()
    {
        var home = new RunningStatistics.ExpandingHistogram([-2.0, -1.5, -1.0, -0.5, 0.0]);
        foreach (var x in PropertyHelpers.NormalSamples(60, -1.0, 1.5, 4823))
        {
            home.Fit(x);
        }

        var foreign = new RunningStatistics.ExpandingHistogram([0.0, 1.0, 2.0]);
        foreach (var x in PropertyHelpers.NormalSamples(50, 1.5, 1.2, 4824))
        {
            foreign.Fit(x);
        }

        var intoHome = home.Clone();
        intoHome.InexactMerge(foreign);
        Assert.True(intoHome.Width == home.Width, "the merge must keep this histogram's width");
        Assert.True(intoHome.Nobs == home.Nobs + foreign.Nobs, "merge count identity");
        Assert.True(intoHome.Nobs == SumCounts(intoHome), "midpoint replay mass identity");

        var homeEdges = EdgesOf(home);
        var mergedEdges = EdgesOf(intoHome);
        for (var i = 1; i < mergedEdges.Count; i++)
        {
            Assert.True(mergedEdges[i] - mergedEdges[i - 1] == home.Width, "merged grid lost its uniform spacing");
        }

        // The merged grid covers the receiver's range and reaches the cells the
        // replayed midpoints land in, so it grows to cover the union. The
        // receiver's lowest and highest live edges are lattice points, so the
        // growth sits on whole cell steps, and where growth happened the new
        // edge hugs the replayed mass it had to cover.
        var lowestMidpoint = double.PositiveInfinity;
        var highestMidpoint = double.NegativeInfinity;
        foreach (var bin in foreign.Bins)
        {
            if (bin.Nobs == 0) continue;
            lowestMidpoint = Math.Min(lowestMidpoint, bin.Midpoint);
            highestMidpoint = Math.Max(highestMidpoint, bin.Midpoint);
        }

        var lowShift = (homeEdges[0] - mergedEdges[0]) / home.Width;
        Assert.True(lowShift >= 0 && lowShift == Math.Round(lowShift),
                    "the merged grid slid off the receiver's lattice");
        if (mergedEdges[0] < homeEdges[0])
        {
            Assert.True(mergedEdges[0] <= lowestMidpoint && mergedEdges[0] > lowestMidpoint - home.Width,
                        "the expansion below the receiver is not the minimal covering cell");
        }

        var highShift = (mergedEdges[mergedEdges.Count - 1] - homeEdges[homeEdges.Count - 1]) / home.Width;
        Assert.True(highShift >= 0 && highShift == Math.Round(highShift),
                    "the merged grid slid off the receiver's lattice above");
        if (mergedEdges[mergedEdges.Count - 1] > homeEdges[homeEdges.Count - 1])
        {
            var top = Math.Max(homeEdges[homeEdges.Count - 1], highestMidpoint);
            // A midpoint that sits exactly on a lattice edge starts the cell above it,
            // so that cell's top edge sits one width past the midpoint. Equality is
            // still the minimal covering cell; only growing past it fails.
            Assert.True(mergedEdges[mergedEdges.Count - 1] >= highestMidpoint &&
                        mergedEdges[mergedEdges.Count - 1] - home.Width <= highestMidpoint,
                        "the expansion above the receiver is not the minimal covering cell");
        }

        // The other direction keeps its own invariants; the cell-level results
        // may differ by replay order, and nothing here claims they match.
        var intoForeign = foreign.Clone();
        intoForeign.InexactMerge(home);
        Assert.True(intoForeign.Width == foreign.Width, "the receiving grid's width is its own forever");
        Assert.True(intoForeign.Nobs == SumCounts(intoForeign), "reverse replay mass identity");
        var reverseEdges = EdgesOf(intoForeign);
        for (var i = 1; i < reverseEdges.Count; i++)
        {
            Assert.True(reverseEdges[i] - reverseEdges[i - 1] == foreign.Width, "reverse merged grid lost uniform spacing");
        }
    }

    [Fact]
    public void Gate_ExpandingHistogram_InexactMergeRejectedByCapKeepsState()
    {
        // A source grid too far away for this histogram's cap: the replay must refuse
        // and leave the receiver exactly as it was, counts, edges and count included.
        var home = new RunningStatistics.ExpandingHistogram([0.0, 1.0, 2.0], 10);
        home.Fit(0.5);
        home.Fit(1.5);
        var homeCounts = CountsOf(home);
        var homeEdges = EdgesOf(home);

        var foreign = new RunningStatistics.ExpandingHistogram([10.0, 11.0, 12.0]);
        foreign.Fit(10.5);
        foreign.Fit(11.5);

        var receiver = home.Clone();
        Assert.Throws<ArgumentException>(() => receiver.InexactMerge(foreign));
        Assert.True(receiver.Nobs == home.Nobs, "the rejected replay changed the count");
        Assert.True(CountsOf(receiver).SequenceEqual(homeCounts), "the rejected replay touched the counts");
        Assert.True(EdgesOf(receiver).SequenceEqual(homeEdges), "the rejected replay touched the grid");

        // The same refusal answers when the midpoint is so far out that the index
        // itself is refused before the span is compared.
        var veryFar = new RunningStatistics.ExpandingHistogram([1_000_000.0, 1_000_001.0, 1_000_002.0]);
        veryFar.Fit(1_000_000.5);

        receiver = home.Clone();
        Assert.Throws<ArgumentException>(() => receiver.InexactMerge(veryFar));
        Assert.True(receiver.Nobs == home.Nobs, "the far rejected replay changed the count");
        Assert.True(CountsOf(receiver).SequenceEqual(homeCounts), "the far rejected replay touched the counts");
        Assert.True(EdgesOf(receiver).SequenceEqual(homeEdges), "the far rejected replay touched the grid");
    }
}
