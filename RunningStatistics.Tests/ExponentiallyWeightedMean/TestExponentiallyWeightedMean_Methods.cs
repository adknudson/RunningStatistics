using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.ExponentiallyWeightedMean;

public partial class TestExponentiallyWeightedMean
{
    // The gates compare a candidate against a two-pass reference: the weights
    // alpha, alpha·(1 − alpha), ... oldest, recomputed for the whole stream and
    // normalized. That is the convention the production class documents - the
    // mass-corrected exponential average - so a candidate that dropped the
    // correction (Julia's uncorrected constant-weight smooth) would read short
    // streams low by (1 − alpha)^n and fail these bands.

    private static double EwmaReference(List<double> xs, double alpha)
    {
        var weightedSum = 0.0;
        var weightTotal = 0.0;
        for (var i = 0; i < xs.Count; i++)
        {
            var w = alpha * Math.Pow(1.0 - alpha, (double)(xs.Count - 1 - i));
            weightedSum += w * xs[i];
            weightTotal += w;
        }

        return weightedSum / weightTotal;
    }

    [Fact]
    public void Gate_ExponentiallyWeightedMean_SingleFitReadsObservation()
    {
        // The first observation of a fresh statistic reads itself exactly: the
        // mass correction gives the first weight full relative weight.
        foreach (var x in new[] { 3.25, -7.5, 1e-9, 1e12 })
        {
            var stat = new RunningStatistics.ExponentiallyWeightedMean(0.1);
            stat.Fit(x);
            Assert.Equal(x, stat.Value);
        }

        // Reset returns the statistic to that state.
        var resetStat = new RunningStatistics.ExponentiallyWeightedMean(0.1);
        resetStat.Fit(1.0, 5);
        resetStat.Reset();
        Assert.Equal(0, resetStat.Nobs);
        Assert.Equal(double.NaN, resetStat.Value);
        resetStat.Fit(2.5);
        Assert.Equal(2.5, resetStat.Value);
    }

    [Fact]
    public void Gate_ExponentiallyWeightedMean_MatchesRecomputedReference()
    {
        // Every readout of a seeded stream must match the two-pass weighted
        // average. Several factors, several shapes.
        var alphas = new[] { 0.02, 0.05, 0.25, 0.7 };
        foreach (var alpha in alphas)
        {
            var xs = PropertyHelpers.UniformUnit(600, 2026_1129L + (long)(alpha * 100));
            var reference = EwmaReference(xs, alpha);

            var loop = new RunningStatistics.ExponentiallyWeightedMean(alpha);
            foreach (var x in xs) loop.Fit(x);
            Assert.True(Math.Abs(loop.Value - reference) <= 1e-8 * Math.Abs(reference),
                        $"loop vs reference: {PropertyHelpers.Describe("loop", reference, loop.Value)}");

            var batch = new RunningStatistics.ExponentiallyWeightedMean(alpha);
            batch.Fit(xs);
            Assert.True(Math.Abs(batch.Value - reference) <= 1e-8 * Math.Abs(reference),
                        $"batch vs reference: {PropertyHelpers.Describe("batch", reference, batch.Value)}");
        }
    }

    [Fact]
    public void Gate_ExponentiallyWeightedMean_KappaSweepWithinTolerance()
    {
        // The mean far off zero: an exponentially weighted average is linear in
        // the values, so a stable implementation keeps a relative error near
        // machine epsilon no matter the offset. Kappa 1 to 1e12, bands of a
        // hundredth of a percent.
        var sets = PropertyHelpers.KappaSweep(100, 12, 2026_1125L);
        foreach (var alpha in new[] { 0.05, 0.3, 0.6 })
        {
            for (var d = 0; d <= 12; d++)
            {
                var xs = sets[d];
                var reference = EwmaReference(xs, alpha);
                var stat = new RunningStatistics.ExponentiallyWeightedMean(alpha);
                foreach (var x in xs) stat.Fit(x);
                Assert.True(Math.Abs(stat.Value - reference) <= 1e-8 * Math.Abs(reference),
                            $"kappa {Math.Pow(10.0, d):E0}, alpha {alpha}: {PropertyHelpers.Describe("loop vs reference", reference, stat.Value)}");
            }
        }
    }

    [Fact]
    public void Gate_ExponentiallyWeightedMean_WeightedFitEqualsLoop()
    {
        // Fit(value, count) must equal count single fits, and from a fresh
        // statistic it reads the value exactly: the mass correction says the
        // batch carries the whole relative weight at first.
        foreach (var alpha in new[] { 0.05, 0.25, 0.5 })
        {
            foreach (var value in new[] { 0.1, 1.0 / 3.0, 1.7, -42.5 })
            {
                const long count = 10_003;
                var loop = new RunningStatistics.ExponentiallyWeightedMean(alpha);
                for (var k = 0L; k < count; k++) loop.Fit(value);

                var weighted = new RunningStatistics.ExponentiallyWeightedMean(alpha);
                weighted.Fit(value, count);

                Assert.Equal(value, weighted.Value);
                Assert.True(Math.Abs(weighted.Value - loop.Value) <= 1e-8 * Math.Abs(value),
                            $"weighted vs loop for {value} at alpha {alpha}: {PropertyHelpers.Describe("weighted vs loop", loop.Value, weighted.Value)}");
            }
        }
    }

    [Fact]
    public void Gate_ExponentiallyWeightedMean_DecayClosedFormIdentities()
    {
        // Pinned identities of the mass-corrected convention. One: a constant
        // stream reads the constant, by loop and by weighted fit. Two: a run of
        // copies after a prefix blends that prefix with the constant by the
        // decay (1 − alpha)^k, and that blend is the two-pass reference of the
        // concatenated stream. Three: the weighted fit equals the loop of that
        // many single fits.
        foreach (var alpha in new[] { 0.05, 0.2, 0.55 })
        {
            foreach (var c in new[] { 2.5, -40.0, 1e9 })
            {
                var loop = new RunningStatistics.ExponentiallyWeightedMean(alpha);
                foreach (var x in PropertyHelpers.Constant(700, c)) loop.Fit(x);
                Assert.True(Math.Abs(loop.Value - c) <= 1e-10 * Math.Abs(c),
                            $"constant loop for {c} at alpha {alpha}: {PropertyHelpers.Describe("loop vs constant", c, loop.Value)}");

                var weighted = new RunningStatistics.ExponentiallyWeightedMean(alpha);
                weighted.Fit(c, 300);
                Assert.Equal(c, weighted.Value);
            }

            var prefix = PropertyHelpers.NormalSamples(150, 12.0, 3.0, 98_261_129L);
            const int k = 40;
            var blended = new List<double>(prefix);
            for (var j = 0; j < k; j++) blended.Add(7.25);
            var reference = EwmaReference(blended, alpha);

            var byLoop = new RunningStatistics.ExponentiallyWeightedMean(alpha);
            foreach (var x in prefix) byLoop.Fit(x);
            for (var j = 0; j < k; j++) byLoop.Fit(7.25);

            var byWeight = new RunningStatistics.ExponentiallyWeightedMean(alpha);
            foreach (var x in prefix) byWeight.Fit(x);
            byWeight.Fit(7.25, k);

            var scale = Math.Abs(reference);
            Assert.True(Math.Abs(byLoop.Value - reference) <= 1e-8 * scale,
                        $"loop vs concatenated reference: {PropertyHelpers.Describe("loop", reference, byLoop.Value)}");
            Assert.True(Math.Abs(byWeight.Value - reference) <= 1e-8 * scale,
                        $"weighted vs concatenated reference: {PropertyHelpers.Describe("weighted", reference, byWeight.Value)}");
        }
    }

    [Fact]
    public void Gate_ExponentiallyWeightedMean_MergeMatchesConcatenation()
    {
        // Same alpha: the merge is exact for the stream this statistic saw
        // followed by the other's. Nobs adds; the value matches the two-pass
        // reference of the concatenation. The associativity of that contract is
        // checked the same way on a three-chunk split.
        const double alpha = 0.15;
        var chunkA = PropertyHelpers.UniformUnit(120, 771_129L);
        var chunkB = PropertyHelpers.NormalSamples(60, 50.0, 2.0, 781_129L);
        var chunkC = PropertyHelpers.OffsetSpread(40, 1e6, 4.0, 791_129L);

        var all = new List<double>(chunkA);
        all.AddRange(chunkB);
        all.AddRange(chunkC);
        var concat = EwmaReference(all, alpha);

        var a = new RunningStatistics.ExponentiallyWeightedMean(alpha);
        var b = new RunningStatistics.ExponentiallyWeightedMean(alpha);
        var c = new RunningStatistics.ExponentiallyWeightedMean(alpha);
        foreach (var x in chunkA) a.Fit(x);
        foreach (var x in chunkB) b.Fit(x);
        foreach (var x in chunkC) c.Fit(x);

        var merged = a.Clone();
        merged.Merge(b);
        Assert.True(Math.Abs(merged.Value - EwmaReference(ListConcat(chunkA, chunkB), alpha)) <=
                    1e-8 * Math.Abs(concat), "two-chunk merge vs reference");
        Assert.Equal(chunkA.Count + chunkB.Count, merged.Nobs);

        var left = a.Clone();
        left.Merge(b);
        left.Merge(c);
        var right = b.Clone();
        right.Merge(c);
        var grouped = a.Clone();
        grouped.Merge(right);

        var scale = Math.Abs(concat);
        Assert.True(Math.Abs(left.Value - concat) <= 1e-8 * scale,
                    $"(a+b)+c vs reference: {PropertyHelpers.Describe("(a+b)+c", concat, left.Value)}");
        Assert.True(Math.Abs(grouped.Value - concat) <= 1e-8 * scale,
                    $"a+(b+c) vs reference: {PropertyHelpers.Describe("a+(b+c)", concat, grouped.Value)}");
        Assert.Equal(left.Nobs, grouped.Nobs);

        // An incompatible merge throws and leaves this statistic alone.
        var mismatched = new RunningStatistics.ExponentiallyWeightedMean(0.4);
        foreach (var x in chunkB) mismatched.Fit(x);
        var valueBefore = a.Value;
        var nobsBefore = a.Nobs;
        Assert.Throws<ArgumentException>(() => a.Merge(mismatched));
        Assert.Equal(valueBefore, a.Value);
        Assert.Equal(nobsBefore, a.Nobs);

        // An empty merge is the identity on both sides.
        var filled = new RunningStatistics.ExponentiallyWeightedMean(alpha);
        foreach (var x in chunkA) filled.Fit(x);
        var before = filled.Value;
        var fresh = new RunningStatistics.ExponentiallyWeightedMean(alpha);
        filled.Merge(fresh);
        Assert.Equal(before, filled.Value);
        var receiver = new RunningStatistics.ExponentiallyWeightedMean(alpha);
        receiver.Merge(filled);
        Assert.Equal(filled.Nobs, receiver.Nobs);
        Assert.Equal(before, receiver.Value);
    }

    private static List<double> ListConcat(List<double> left, List<double> right)
    {
        var joined = new List<double>(left);
        joined.AddRange(right);
        return joined;
    }

    [Fact]
    public void Gate_ExponentiallyWeightedMean_InexactMergeReplayBand()
    {
        // Different alphas: the replay fits the other statistic's value, taken
        // at the other's count, through this statistic's fold. The result must
        // match a two-pass reference of that replay stream, and a same-pair
        // InexactMerge must be the exact merge, bitwise.
        const double alpha = 0.1;
        var chunkA = PropertyHelpers.UniformUnit(80, 60_1129L);
        var other = new RunningStatistics.ExponentiallyWeightedMean(0.4);
        var chunkB = PropertyHelpers.NormalSamples(60, 10.0, 1.5, 61_1129L);
        foreach (var x in chunkB) other.Fit(x);

        var merged = new RunningStatistics.ExponentiallyWeightedMean(alpha);
        foreach (var x in chunkA) merged.Fit(x);
        merged.InexactMerge(other);

        var replay = new List<double>(chunkA);
        for (var j = 0; j < chunkB.Count; j++) replay.Add(other.Value);
        var reference = EwmaReference(replay, alpha);
        Assert.True(Math.Abs(merged.Value - reference) <= 1e-8 * Math.Max(1.0, Math.Abs(reference)),
                    $"replay vs blend reference: {PropertyHelpers.Describe("replay", reference, merged.Value)}");
        Assert.Equal(chunkA.Count + chunkB.Count, merged.Nobs);

        // Same alpha: InexactMerge routes to the exact merge, so the results
        // are bitwise the same object-for-object.
        var sameAlpha = new RunningStatistics.ExponentiallyWeightedMean(alpha);
        foreach (var x in chunkB) sameAlpha.Fit(x);
        var exact = new RunningStatistics.ExponentiallyWeightedMean(alpha);
        foreach (var x in chunkA) exact.Fit(x);
        exact.Merge(sameAlpha);
        var inexactTwin = new RunningStatistics.ExponentiallyWeightedMean(alpha);
        foreach (var x in chunkA) inexactTwin.Fit(x);
        inexactTwin.InexactMerge(sameAlpha);
        Assert.Equal(exact.Value, inexactTwin.Value);
    }

    [Fact]
    public void Gate_ExponentiallyWeightedMean_DegeneratePaths()
    {
        // NaN readouts for too few observations, never a throw.
        var fresh = new RunningStatistics.ExponentiallyWeightedMean(0.2);
        Assert.Equal(double.NaN, fresh.Value);
        fresh.Fit(1.5, 0);
        Assert.Equal(double.NaN, fresh.Value);
        fresh.Fit(new List<double>());
        Assert.Equal(double.NaN, fresh.Value);
        Assert.Equal(0, fresh.Nobs);

        // A reset leaves nothing readable.
        var stat = new RunningStatistics.ExponentiallyWeightedMean(0.2);
        stat.Fit(4.0, 3);
        stat.Reset();
        Assert.Equal(double.NaN, stat.Value);

        // A clone reads state equivalent to the original and keeps its own.
        var xs = PropertyHelpers.OffsetSpread(50, 1e9, 7.0, 2026_1126L);
        foreach (var x in xs) stat.Fit(x);
        var clone = stat.Clone();
        Assert.Equal(stat.Nobs, clone.Nobs);
        Assert.Equal(stat.Value, clone.Value);
        clone.Fit(xs[0]);
        var extended = new List<double>(xs);
        extended.Add(xs[0]);
        var expected = EwmaReference(extended, 0.2);
        Assert.True(Math.Abs(clone.Value - expected) <= 1e-8 * Math.Abs(expected),
                    "clone reads its own extended stream, not the original's");

        // The batch route agrees with the loop within rounding on the kappa
        // sweep, exercising the base class fold-into-a-copy path.
        for (var d = 0; d <= 12; d++)
        {
            var kappaStream = PropertyHelpers.KappaStream(100, Math.Pow(10.0, d), 2026_1127L + d);
            var batch = new RunningStatistics.ExponentiallyWeightedMean(0.3);
            batch.Fit(kappaStream);
            var loop = new RunningStatistics.ExponentiallyWeightedMean(0.3);
            foreach (var x in kappaStream) loop.Fit(x);
            var scale = Math.Max(Math.Abs(batch.Value), Math.Abs(loop.Value));
            Assert.True(Math.Abs(batch.Value - loop.Value) <= 1e-8 * scale,
                        $"batch vs loop at kappa {Math.Pow(10.0, d):E0}: {PropertyHelpers.Describe("batch vs loop", loop.Value, batch.Value)}");
        }
    }
}
