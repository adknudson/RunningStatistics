using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.HyperLogLog;

/// <summary>
/// Correctness gates for HyperLogLog (issue #36). Every dataset has a fixed seed, so a
/// red fact reproduces exactly. A red fact means the sketch, the hash mixer or the
/// estimator is wrong: fix the implementation, and do not widen a band to make a fact
/// pass. Each band here is six standard errors of the sketch plus one, roughly three
/// times the spread the algorithm keeps by design. That margin catches a broken
/// estimator or a weak hash. An unlucky draw stays inside the band.
/// </summary>
public class TestHyperLogLog
{
    private static long _ExactDistinct(IEnumerable<double> xs)
    {
        var seen = new HashSet<double>();
        foreach (var x in xs)
        {
            seen.Add(x);
        }
        return seen.Count;
    }

    [Fact]
    public void Gate_HyperLogLogEstimatesWithinBandOfExact()
    {
        // Uniform streams of distinct doubles at three precisions: the estimate must stay
        // within six standard errors of the exact distinct count, plus one absolute so the
        // tiniest counts are not judged by a band narrower than one item.
        foreach (var p in new[] { 10, 12, 14 })
        {
            var sigma = 1.04 / Math.Sqrt(1 << p);
            foreach (var n in new[] { 1, 7, 64, 1000, 20_000, 100_000 })
            {
                var xs = PropertyHelpers.UniformUnit(n, 20261129_000L + n);
                var exact = (double)_ExactDistinct(xs);
                var stat = new RunningStatistics.HyperLogLog<double>(p);
                stat.Fit(xs);

                var band = 6.0 * sigma * exact + 1.0;
                Assert.True(Math.Abs(stat.Estimate - exact) <= band,
                            $"p={p} n={n}: {PropertyHelpers.Describe("estimate vs exact distinct", exact, stat.Estimate)}, band {band:E2}");
            }

            // Triplicate stream: the distinct count stays m while observations triple.
            var m = 2003;
            var xsM = PropertyHelpers.UniformUnit(m, 20261129_777L);
            var tripled = new List<double>();
            for (var i = 0; i < m; i++)
            {
                tripled.Add(xsM[i]);
                tripled.Add(xsM[i]);
                tripled.Add(xsM[i]);
            }
            var statT = new RunningStatistics.HyperLogLog<double>(p);
            statT.Fit(tripled);
            var bandT = 6.0 * sigma * m + 1.0;
            Assert.True(Math.Abs(statT.Estimate - m) <= bandT && statT.Nobs == 3L * m,
                        $"p={p} triplicate of {m} distinct: {PropertyHelpers.Describe("estimate vs exact distinct", (double)m, statT.Estimate)}, band {bandT:E2}");
        }
    }

    [Fact]
    public void Gate_HyperLogLogAdversarialStreamsWithinBand()
    {
        // Streams a weak hash mixer would ruin: consecutive integers, and integers offset
        // to 1e12 where every double shares its exponent bits. All values are distinct, so
        // the exact count is the length, and the band is six standard errors plus one.
        const int p = 12;
        var sigma = 1.04 / Math.Sqrt(1 << p);

        var run = new List<double>(50_000);
        for (var i = 0; i < 50_000; i++) run.Add((double)i);
        var runStat = new RunningStatistics.HyperLogLog<double>(p);
        runStat.Fit(run);
        var band = 6.0 * sigma * 50_000 + 1.0;
        Assert.True(Math.Abs(runStat.Estimate - 50_000) <= band,
                    $"p={p} consecutive integers n=50000: {PropertyHelpers.Describe("estimate vs exact distinct", 50_000.0, runStat.Estimate)}, band {band:E2}");

        var offset = new List<double>(20_000);
        for (var i = 0; i < 20_000; i++) offset.Add(1e12 + i);
        var offsetStat = new RunningStatistics.HyperLogLog<double>(p);
        offsetStat.Fit(offset);
        var bandO = 6.0 * sigma * 20_000 + 1.0;
        Assert.True(Math.Abs(offsetStat.Estimate - 20_000) <= bandO,
                    $"p={p} 1e12-offset integers n=20000: {PropertyHelpers.Describe("estimate vs exact distinct", 20_000.0, offsetStat.Estimate)}, band {bandO:E2}");

        // One dense double value repeated with jitter at the last ulp: still distinct-heavy.
        var jitter = new List<double>(10_000);
        for (var i = 0; i < 10_000; i++) jitter.Add(0.5 + 1e-16 * i);
        var jitterStat = new RunningStatistics.HyperLogLog<double>(p);
        jitterStat.Fit(jitter);
        var exactJ = (double)_ExactDistinct(jitter);
        var bandJ = 6.0 * sigma * exactJ + 1.0;
        Assert.True(Math.Abs(jitterStat.Estimate - exactJ) <= bandJ,
                    $"p={p} ulp-jitter stream: {PropertyHelpers.Describe("estimate vs exact distinct", exactJ, jitterStat.Estimate)}, band {bandJ:E2}");
    }

    [Fact]
    public void Gate_HyperLogLogWeightedEqualsLoop()
    {
        // A weighted fit of a value must land the sketch exactly where that many single
        // fits do: the update is an idempotent max, so the register arrays agree bit for
        // bit and the two estimates are the same double.
        foreach (var value in new[] { 0.1, -3.0, 1e12 })
        {
            const long count = 10_003;

            var weighted = new RunningStatistics.HyperLogLog<double>();
            weighted.Fit(value, count);

            var loop = new RunningStatistics.HyperLogLog<double>();
            for (var k = 0L; k < count; k++) loop.Fit(value);

            Assert.Equal(loop.Estimate, weighted.Estimate);
            Assert.Equal(loop.Nobs, weighted.Nobs);

            // The batch route folds into a fresh sketch and merges it, so it must agree
            // with the single-fit loop over the same values.
            var vals = new List<double>();
            for (var k = 0; k < 30; k++) vals.Add(value);

            var batch = new RunningStatistics.HyperLogLog<double>();
            batch.Fit(vals);
            var loop30 = new RunningStatistics.HyperLogLog<double>();
            foreach (var v in vals) loop30.Fit(v);

            Assert.Equal(loop30.Estimate, batch.Estimate);
            Assert.Equal(30L, batch.Nobs);
        }
    }

    [Fact]
    public void Gate_HyperLogLogMergeAssociativityCommutativity()
    {
        // Register-wise max is exact, so the merge order must not move the estimate at all:
        // the two groupings and the swapped merge read back the same double. The merged
        // estimate must also sit within the band of the exact union count.
        const int p = 12;
        var a = new RunningStatistics.HyperLogLog<double>(p);
        var b = new RunningStatistics.HyperLogLog<double>(p);
        var c = new RunningStatistics.HyperLogLog<double>(p);
        a.Fit(PropertyHelpers.UniformUnit(1500, 36001L));
        b.Fit(PropertyHelpers.UniformUnit(2500, 36002L));
        c.Fit(PropertyHelpers.UniformUnit(3500, 36003L));

        var left = a.Clone();
        left.Merge(b);
        left.Merge(c);

        var bc = b.Clone();
        bc.Merge(c);
        var right = a.Clone();
        right.Merge(bc);
        Assert.Equal(left.Estimate, right.Estimate);

        var ab = a.Clone();
        ab.Merge(b);
        var ba = b.Clone();
        ba.Merge(a);
        Assert.Equal(ab.Estimate, ba.Estimate);

        var all = new List<double>();
        all.AddRange(PropertyHelpers.UniformUnit(1500, 36001L));
        all.AddRange(PropertyHelpers.UniformUnit(2500, 36002L));
        all.AddRange(PropertyHelpers.UniformUnit(3500, 36003L));
        var exact = (double)_ExactDistinct(all);
        var sigma = 1.04 / Math.Sqrt(1 << p);
        var band = 6.0 * sigma * exact + 1.0;
        Assert.True(Math.Abs(left.Estimate - exact) <= band,
                    $"merged union: {PropertyHelpers.Describe("estimate vs exact distinct", exact, left.Estimate)}, band {band:E2}");
    }

    [Fact]
    public void Gate_HyperLogLogCloneEquivalence()
    {
        var stat = new RunningStatistics.HyperLogLog<double>(10);
        stat.Fit(PropertyHelpers.UniformUnit(5000, 36004L));
        var clone = stat.Clone();

        Assert.Equal(stat.Estimate, clone.Estimate);
        Assert.Equal(stat.Nobs, clone.Nobs);
        Assert.Equal(stat.Precision, clone.Precision);
        Assert.Equal(0L, stat.CloneEmpty().Nobs);
        Assert.Equal(0.0, stat.CloneEmpty().Estimate);
    }

    [Fact]
    public void Gate_HyperLogLogDegeneratePaths()
    {
        foreach (var p in new[] { 4, 10, 18 })
        {
            var empty = new RunningStatistics.HyperLogLog<double>(p);
            Assert.Equal(0.0, empty.Estimate);

            // A constant stream holds one distinct value: the estimate must read one,
            // within its own sketch band (at p=4 that band is wide, and it is the same
            // six-standard-errors rule the accuracy gates use).
            var constant = new RunningStatistics.HyperLogLog<double>(p);
            for (var k = 0; k < 9999; k++) constant.Fit(42.5);
            var sigma = 1.04 / Math.Sqrt(1 << p);
            Assert.True(Math.Abs(constant.Estimate - 1.0) <= 6.0 * sigma + 1.0,
                        $"p={p} constant stream: {PropertyHelpers.Describe("estimate vs exact distinct", 1.0, constant.Estimate)}, band {6.0 * sigma + 1.0:E2}");
            Assert.Equal(9999L, constant.Nobs);

            constant.Reset();
            Assert.Equal(0L, constant.Nobs);
            Assert.Equal(0.0, constant.Estimate);
        }
    }

    [Fact]
    public void Gate_HyperLogLogPrecisionBounds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.HyperLogLog<double>(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.HyperLogLog<double>(19));
        Assert.Throws<ArgumentNullException>(() => new RunningStatistics.HyperLogLog<double>((Func<double, ulong>)null));

        var low = new RunningStatistics.HyperLogLog<double>(4);
        var high = new RunningStatistics.HyperLogLog<double>(18);
        Assert.Throws<ArgumentException>(() => low.Merge(high));
        Assert.Throws<ArgumentException>(() => high.Merge(low));

        // The boundary precisions must work and keep their bands on a real stream.
        foreach (var p in new[] { 4, 18 })
        {
            var xs = PropertyHelpers.UniformUnit(5000, 36005L);
            var stat = new RunningStatistics.HyperLogLog<double>(p);
            stat.Fit(xs);
            var sigma = 1.04 / Math.Sqrt(1 << p);
            var band = 6.0 * sigma * 5000 + 1.0;
            Assert.True(Math.Abs(stat.Estimate - 5000) <= band,
                        $"boundary precision p={p}: {PropertyHelpers.Describe("estimate vs exact distinct", 5000.0, stat.Estimate)}, band {band:E2}");
        }
    }
}
