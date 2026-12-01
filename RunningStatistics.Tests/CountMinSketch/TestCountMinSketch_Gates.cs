using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.CountMinSketch;

/// <summary>
/// Correctness gates for CountMinSketch (issue #42). Every stream is built from a
/// fixed seed and the sketch hashes with fixed constants, so a red fact reproduces
/// exactly, in this run and in the next one. The unconditional guarantee is that the
/// readout never sits below the true count, and the gates assert that for every
/// distinct observation. The probability half — the excess above a fraction of the
/// stream — is checked at six times the expected per-family collision load: an
/// observation would need every family's collision count to land far above its
/// mean at once, and with these shapes that is out of reach for every seeded draw
/// here by a wide margin. The exact reference is the two-pass cell count: the
/// sketch's own counters hold, per cell and per family, the number of stream items
/// that hashed there, and the minimum over the families is what the readout must
/// return, cell for cell, exactly.
/// </summary>
public class TestCountMinSketch_Gates
{
    private static double[] HeavyValues { get; } = new[] { 7.0, 8.5, 9.25, 10.5 };

    private static int[] HeavyReps { get; } = new[] { 20_000, 10_000, 4_000, 1_500 };

    /// <summary>
    /// A skewed-frequency stream: four heavy items with the given repetitions, then
    /// <paramref name="singletons"/> draws from (0,1), each one distinct and far from
    /// the heavy values.
    /// </summary>
    private static List<double> SkewedStream(int singletons, long seed)
    {
        PropertyHelpers.Seed(seed);
        var xs = new List<double>();
        for (var i = 0; i < HeavyValues.Length; i++)
        {
            for (var r = 0; r < HeavyReps[i]; r++) xs.Add(HeavyValues[i]);
        }

        for (var i = 0; i < singletons; i++) xs.Add(PropertyHelpers.NextUnit());
        return xs;
    }

    private static Dictionary<double, long> TrueCounts(List<double> xs)
    {
        var counts = new Dictionary<double, long>();
        foreach (var x in xs)
        {
            counts[x] = counts.TryGetValue(x, out var seen) ? seen + 1 : 1;
        }

        return counts;
    }

    /// <summary>
    /// The two-pass reference counters: for every family, how many stream items land
    /// in each cell. The sketch's counters must equal these exactly, so the
    /// reference readout below is the readout the sketch must return.
    /// </summary>
    private static List<Dictionary<int, long>> CellCounts(List<double> xs, Func<double, ulong> hash, int k, int w)
    {
        var maps = new List<Dictionary<int, long>>(k);
        for (var j = 0; j < k; j++)
        {
            var map = new Dictionary<int, long>();
            foreach (var x in xs)
            {
                var cell = RunningStatistics.CountMinSketch<double>.Cell(hash(x), j, w);
                map[cell] = map.TryGetValue(cell, out var seen) ? seen + 1 : 1;
            }

            maps.Add(map);
        }

        return maps;
    }

    private static long CellMinFor(double item, List<Dictionary<int, long>> counts, Func<double, ulong> hash, int w)
    {
        var least = long.MaxValue;
        for (var j = 0; j < counts.Count; j++)
        {
            var seen = counts[j].TryGetValue(RunningStatistics.CountMinSketch<double>.Cell(hash(item), j, w), out var got) ? got : 0L;
            if (seen < least) least = seen;
        }

        return least;
    }

    /// <summary>
    /// Items a gate probes: every heavy value, a slice of the singletons, and some
    /// values no stream here contains.
    /// </summary>
    private static List<double> Probes(List<double> xs)
    {
        var probes = new List<double>(HeavyValues);
        for (var i = 0; i < xs.Count && probes.Count < 300 + HeavyValues.Length; i++)
        {
            if (xs[i] < 1.0) probes.Add(xs[i]);
        }

        probes.Add(-1.0);
        probes.Add(-2.25);
        probes.Add(1234.5);
        return probes;
    }

    [Fact]
    public void Gate_CountMinSketch_UpperBoundAlways()
    {
        // The unconditional half of the contract: the readout never sits below the
        // true count, for every distinct observation of a seeded skewed stream.
        var xs = SkewedStream(80_000, 20261129_4201L);
        var trueCounts = TrueCounts(xs);
        foreach (var (k, w) in new[] { (3, 50), (8, 250) })
        {
            var stat = new RunningStatistics.CountMinSketch<double>(k, w);
            stat.Fit(xs);
            Assert.Equal((long)xs.Count, stat.Nobs);
            foreach (var (item, trueCount) in trueCounts)
            {
                Assert.True(stat.Count(item) >= trueCount,
                            $"k={k} w={w} count under true: {PropertyHelpers.Describe("lower bound", (double)trueCount, (double)stat.Count(item))}");
            }
        }
    }

    [Fact]
    public void Gate_CountMinSketch_TwoPassCellReference()
    {
        // The exact gate: the readout must equal the minimum over the k families of
        // the two-pass true per-cell count, for heavy items, sampled singletons and
        // items the stream never contains. The reference shares the sketch's cell
        // definition through the internal helper, so this pins the fit path, the
        // readout path and the family derivation all at once.
        var xs = SkewedStream(30_000, 20261129_4202L);
        const int k = 8;
        const int w = 251;
        Func<double, ulong> hash = x => (ulong)x.GetHashCode() ^ 0x2545F4914F6CDD1DUL;

        var stat = new RunningStatistics.CountMinSketch<double>(k, w, hash);
        stat.Fit(xs);
        var reference = CellCounts(xs, hash, k, w);
        foreach (var item in Probes(xs))
        {
            Assert.Equal(CellMinFor(item, reference, hash, w), stat.Count(item));
        }
    }

    [Fact]
    public void Gate_CountMinSketch_ExcessWithinBound()
    {
        // The probability half, checked at six times the expected per-family
        // collision load N/w. With hashing uniform, every family's excess has
        // expectation at most N/w; the readout takes the minimum of k of them, so
        // all k landing above 6N/w at once is the event of probability (1/6)^k or
        // less under Markov. These shapes put that margin far below the reach of
        // the seeded draws, and the same draw decides the fact every run.
        var xs = SkewedStream(100_000, 20261129_4203L);
        var trueCounts = TrueCounts(xs);
        var n = (double)xs.Count;
        foreach (var (k, w) in new[] { (3, 50), (8, 500), (12, 1000) })
        {
            var stat = new RunningStatistics.CountMinSketch<double>(k, w);
            stat.Fit(xs);
            var bound = 6.0 * n / w;
            foreach (var (item, trueCount) in trueCounts)
            {
                var excess = (double)(stat.Count(item) - trueCount);
                Assert.True(excess <= bound,
                            $"k={k} w={w} excess over bound: {PropertyHelpers.Describe("excess bound", bound, excess)}");
            }
        }
    }

    [Fact]
    public void Gate_CountMinSketch_HeavyItemsNeverMissed()
    {
        // Heavy-hitter detection at threshold 1000. Items whose true count is at
        // least twice the threshold are never missed: the readout never drops
        // below the truth. Items whose true count is a quarter of the threshold
        // or less are never reported above it, because reaching the threshold
        // would need every family to carry 750+ collisions and the expected
        // per-family load here is N/1000.
        var xs = SkewedStream(120_000, 20261129_4204L);
        var trueCounts = TrueCounts(xs);
        var stat = new RunningStatistics.CountMinSketch<double>(12, 1000);
        stat.Fit(xs);
        const long threshold = 1000;
        foreach (var (item, trueCount) in trueCounts)
        {
            if (trueCount >= 2 * threshold)
            {
                Assert.True(stat.Count(item) >= threshold,
                            $"k=12 w=1000 heavy item missed: true {trueCount}, count {stat.Count(item)}, threshold {threshold}");
            }
            else if (trueCount <= threshold / 4)
            {
                Assert.True(stat.Count(item) < threshold,
                            $"k=12 w=1000 light item reported heavy: true {trueCount}, count {stat.Count(item)}, threshold {threshold}");
            }
        }
    }

    [Fact]
    public void Gate_CountMinSketch_ConstructorValidation()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.CountMinSketch<double>(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.CountMinSketch<double>(1025));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.CountMinSketch<double>(10, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.CountMinSketch<double>(10, -100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.CountMinSketch<double>(1024, 8192));
        Assert.Throws<ArgumentNullException>(() => new RunningStatistics.CountMinSketch<double>((Func<double, ulong>)null));

        // The boundary shapes must build and hold the right state, at one family of
        // the minimum width and at the exact 2^22-counter budget.
        var floor = new RunningStatistics.CountMinSketch<double>(1, 4);
        Assert.Equal(0L, floor.Nobs);
        Assert.Equal(0L, floor.Count(7.0));
        Assert.Equal(1, floor.NumHash);
        Assert.Equal(4, floor.Width);

        var ceiling = new RunningStatistics.CountMinSketch<double>(1024, 4096);
        Assert.Equal(0L, ceiling.Nobs);
        Assert.Equal(1 << 22, ceiling.Cells);
    }

    [Fact]
    public void Gate_CountMinSketch_WeightedEqualsLoop()
    {
        // A weighted fit lands exactly where that many single fits do, and the
        // batch routes land where their pair loops do: the counters agree cell
        // for cell, so every probed readout is the same long.
        var weighted = new RunningStatistics.CountMinSketch<double>(6, 300);
        weighted.Fit(7.0, 10_003);
        var loop = new RunningStatistics.CountMinSketch<double>(6, 300);
        for (var r = 0; r < 10_003; r++) loop.Fit(7.0);
        foreach (var probe in new[] { 7.0, 8.5, -1.0 })
        {
            Assert.Equal(loop.Count(probe), weighted.Count(probe));
        }

        Assert.Equal(loop.Nobs, weighted.Nobs);

        var pairs = new List<KeyValuePair<double, long>>
        {
            new(7.0, 100),
            new(8.5, 60),
            new(9.25, 0)
        };
        var batch = new RunningStatistics.CountMinSketch<double>(6, 300);
        batch.Fit(pairs);
        var pairLoop = new RunningStatistics.CountMinSketch<double>(6, 300);
        foreach (var (x, c) in pairs) pairLoop.Fit(x, c);
        foreach (var probe in new[] { 7.0, 8.5, 9.25 })
        {
            Assert.Equal(pairLoop.Count(probe), batch.Count(probe));
        }

        Assert.Equal(160L, batch.Nobs);
    }

    [Fact]
    public void Gate_CountMinSketch_MergeEqualsConcatenatedStream()
    {
        // Julia's merge rule: counters add cell for cell. The merged sketch must
        // read exactly what one sketch reads after seeing both streams one after
        // another, for every probed item and for the total count.
        var xs = SkewedStream(50_000, 20261129_4205L);
        var cut = xs.Count * 2 / 3;
        var first = xs.Slice(0, cut);
        var second = xs.Slice(cut, xs.Count - cut);

        var a = new RunningStatistics.CountMinSketch<double>(6, 300);
        a.Fit(first);
        var b = new RunningStatistics.CountMinSketch<double>(6, 300);
        b.Fit(second);
        var whole = new RunningStatistics.CountMinSketch<double>(6, 300);
        whole.Fit(xs);

        var merged = a.Clone();
        merged.Merge(b);
        foreach (var item in Probes(xs))
        {
            Assert.Equal(whole.Count(item), merged.Count(item));
        }

        Assert.Equal(whole.Nobs, merged.Nobs);
        Assert.Equal(a.Nobs + b.Nobs, merged.Nobs);
    }

    [Fact]
    public void Gate_CountMinSketch_MergeCommutativeAssociative()
    {
        // Cell-wise addition is commutative and associative, so merge order moves
        // no readout: every grouping and every swap reads the same longs.
        var xs = SkewedStream(40_000, 20261129_4206L);
        var a = new RunningStatistics.CountMinSketch<double>(6, 300);
        var b = new RunningStatistics.CountMinSketch<double>(6, 300);
        var c = new RunningStatistics.CountMinSketch<double>(6, 300);
        var third = xs.Count / 3;
        a.Fit(xs.Slice(0, third));
        b.Fit(xs.Slice(third, third));
        c.Fit(xs.Slice(2 * third, xs.Count - 2 * third));

        var left = a.Clone();
        left.Merge(b);
        left.Merge(c);

        var bc = b.Clone();
        bc.Merge(c);
        var right = a.Clone();
        right.Merge(bc);

        var swapped = c.Clone();
        swapped.Merge(b);
        swapped.Merge(a);

        foreach (var item in Probes(xs))
        {
            Assert.Equal(left.Count(item), right.Count(item));
            Assert.Equal(left.Count(item), swapped.Count(item));
        }

        Assert.Equal(left.Nobs, right.Nobs);
        Assert.Equal(left.Nobs, swapped.Nobs);
        Assert.Equal(xs.Count, left.Nobs);
    }

    [Fact]
    public void Gate_CountMinSketch_MergeShapeMismatchThrows()
    {
        // Counters only correspond between sketches of the same shape: a width or
        // family mismatch throws before anything moves.
        Assert.Throws<ArgumentException>(() => new RunningStatistics.CountMinSketch<double>(4, 100).Merge(new RunningStatistics.CountMinSketch<double>(4, 101)));
        Assert.Throws<ArgumentException>(() => new RunningStatistics.CountMinSketch<double>(4, 100).Merge(new RunningStatistics.CountMinSketch<double>(5, 100)));
    }

    [Fact]
    public void Gate_CountMinSketch_CloneEquivalence()
    {
        var stat = new RunningStatistics.CountMinSketch<double>(10, 200);
        var xs = SkewedStream(30_000, 20261129_4207L);
        stat.Fit(xs);
        var clone = stat.Clone();

        foreach (var item in Probes(xs))
        {
            Assert.Equal(stat.Count(item), clone.Count(item));
        }

        Assert.Equal(stat.Nobs, clone.Nobs);
        Assert.Equal(stat.NumHash, clone.NumHash);
        Assert.Equal(stat.Width, clone.Width);

        var fresh = stat.CloneEmpty();
        Assert.Equal(0L, fresh.Nobs);
        Assert.Equal(0L, fresh.Count(7.0));
        Assert.Equal(stat.NumHash, fresh.NumHash);
        Assert.Equal(stat.Width, fresh.Width);

        // Fitting the clone moves only the clone: every family of the fitted item
        // gains the count, so the minimum readout gains it too.
        clone.Fit(7.0, 5);
        Assert.Equal(stat.Count(7.0) + 5, clone.Count(7.0));
        Assert.Equal(30_000L + 35_500L, stat.Nobs);
    }

    [Fact]
    public void Gate_CountMinSketch_ResetClearsReadouts()
    {
        // Reset clears the counters, and refitting the same seeded stream after a
        // reset replays to the same readouts: nothing survives either way, and the
        // hashing carries no state of its run.
        var xs = SkewedStream(20_000, 20261129_4208L);
        var stat = new RunningStatistics.CountMinSketch<double>(5, 64);
        stat.Fit(xs);
        var probes = Probes(xs);
        var before = new List<long>(probes.Count);
        foreach (var item in probes) before.Add(stat.Count(item));

        stat.Reset();
        Assert.Equal(0L, stat.Nobs);
        foreach (var item in probes)
        {
            Assert.Equal(0L, stat.Count(item));
        }

        stat.Fit(xs);
        for (var i = 0; i < probes.Count; i++)
        {
            Assert.Equal(before[i], stat.Count(probes[i]));
        }

        Assert.Equal((long)xs.Count, stat.Nobs);
    }

    [Fact]
    public void Gate_CountMinSketch_OverflowLeavesState()
    {
        // The checked observation total runs before any counter moves, so a
        // rejected fit or merge leaves every readout at its pre-call value,
        // mirroring the total-count guard CountMap uses.
        var stat = new RunningStatistics.CountMinSketch<double>(2, 8);
        const long big = long.MaxValue / 2 + 1;
        stat.Fit(7.0, big);
        Assert.Equal(big, stat.Nobs);
        Assert.Equal(big, stat.Count(7.0));

        Assert.Throws<OverflowException>(() => stat.Fit(7.0, big));
        Assert.Equal(big, stat.Nobs);
        Assert.Equal(big, stat.Count(7.0));

        var other = stat.Clone();
        Assert.Throws<OverflowException>(() => stat.Merge(other));
        Assert.Equal(big, stat.Nobs);
        Assert.Equal(big, stat.Count(7.0));
    }

    [Fact]
    public void Gate_CountMinSketch_DeterministicReadouts()
    {
        // Two independently built sketches over one seeded stream read the same
        // longs, under the default hash and under an explicit one. The sketch's
        // hashing uses fixed constants only, so the Clone and Merge gates above
        // reproduce across processes; C#'s built-in string hash is seeded per
        // process, so reproducible string streams need the explicit hasher, and
        // this fact pins the same behavior for the mergeable numeric route.
        var xs = SkewedStream(25_000, 20261129_4209L);
        var first = new RunningStatistics.CountMinSketch<double>(6, 300);
        var second = new RunningStatistics.CountMinSketch<double>(6, 300);
        first.Fit(xs);
        second.Fit(xs);
        foreach (var item in Probes(xs))
        {
            Assert.Equal(first.Count(item), second.Count(item));
        }

        Func<double, ulong> hash = x => (ulong)x.GetHashCode() * 0x9E3779B97F4A7C15UL;
        var oneHash = new RunningStatistics.CountMinSketch<double>(6, 300, hash);
        var otherHash = new RunningStatistics.CountMinSketch<double>(6, 300, hash);
        oneHash.Fit(xs);
        otherHash.Fit(xs);
        foreach (var item in Probes(xs))
        {
            Assert.Equal(oneHash.Count(item), otherHash.Count(item));
        }
    }
}
