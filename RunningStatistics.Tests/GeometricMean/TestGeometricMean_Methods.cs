using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.GeometricMean;

public partial class TestGeometricMean
{
    [Fact]
    public void GeometricMeanOf_EmptyStream_IsNaN()
    {
        var fresh = new RunningStatistics.GeometricMean();
        Assert.Equal(0, fresh.Nobs);
        Assert.True(double.IsNaN(fresh.Value), "a statistic with no observations reads NaN");
    }

    [Fact]
    public void GeometricMeanOf_SingleValue_RoundsBackToIt()
    {
        // The readout is exp(log(x)) for one observation, so it must land within a couple of
        // ulps back on the value itself at every magnitude.
        foreach (var x in new[] { 2.5, 1e300, 1e-300, 1.0 })
        {
            var stat = new RunningStatistics.GeometricMean();
            stat.Fit(x);
            Assert.True(PropertyHelpers.Within(x, stat.Value, 1e-12),
                        $"single {x}: {PropertyHelpers.Describe("value", x, stat.Value)}");
        }
    }

    [Fact]
    public void GeometricMeanOf_TwoValues_EqualsSquareRootOfProduct()
    {
        // [2, 8]: the product is 16 and its square root is exactly 4. Two tidy values cannot
        // tell a sound log-space fold from a broken product fold, so the gates carry the
        // weight and this fact only pins the arithmetic contract.
        var stat = new RunningStatistics.GeometricMean();
        stat.Fit(2.0);
        stat.Fit(8.0);
        Assert.True(PropertyHelpers.Within(4.0, stat.Value, 1e-12),
                    $"value vs square root of product: {PropertyHelpers.Describe("value", 4.0, stat.Value)}");
    }

    // GeometricMean folds Math.log(x) into the same compensated total Sum keeps beside its
    // sum, and reads exp(logSum / Nobs). Because the product is never formed, streams whose
    // product would overflow or underflow read back the mean the values suggest; the gate
    // below asserts that against the naive product route, which reaches infinity or zero.
    //
    // Cancellation enters differently here than in the Sum gates: the fold's absolute error
    // in the log sum divides by the count through exp's argument, so dropped small terms
    // move the readout by about 1e-14 rather than the whole answer. These gates therefore
    // pin the fold to the two-pass reference and catch a broken pairing or a lost state
    // update; they do not try to punish a missing correction, and no widening of a band is
    // needed - the datasets are seeded, so a failure reproduces.

    [Fact]
    public void Gate_GeometricMean_KappaSweepWithinTolerance()
    {
        // The offset/spread walk, condition number 1 to 1e12. In log space a magnitude walk
        // is gentle: a value twelve decades up has a logarithm only a few tens larger, so
        // this gate mainly pins the fold against a broken pairing rather than punishing
        // magnitude the way the raw-sum gates do.
        const int n = 100;
        var sets = PropertyHelpers.KappaSweep(n, 12, 20251129L);
        for (var d = 0; d <= 12; d++)
        {
            var xs = sets[d];
            var reference = PropertyHelpers.GeometricMeanReference(xs);
            var stat = new RunningStatistics.GeometricMean();
            for (var i = 0; i < n; i++) stat.Fit(xs[i]);
            Assert.True(PropertyHelpers.Within(reference, stat.Value, 1e-8),
                        $"GeometricMean vs reference at kappa {Math.Pow(10.0, d):E0}: {PropertyHelpers.Describe("value", reference, stat.Value)}");
        }
    }

    [Fact]
    public void Gate_GeometricMean_UniformStreamsMatchReference()
    {
        // Seeded uniform streams in (0,1): their products underflow to zero long before a
        // thousand terms are in, so the product route cannot answer these, and the log fold
        // has to carry large negative logarithms to the reference answer.
        foreach (var seed in new[] { 101L, 202L, 303L })
        {
            var xs = PropertyHelpers.UniformUnit(1000, seed);
            var reference = PropertyHelpers.GeometricMeanReference(xs);
            var stat = new RunningStatistics.GeometricMean();
            for (var i = 0; i < xs.Count; i++) stat.Fit(xs[i]);
            Assert.True(PropertyHelpers.Within(reference, stat.Value, 1e-8),
                        $"uniform seed {seed}: {PropertyHelpers.Describe("value", reference, stat.Value)}");
        }
    }

    [Fact]
    public void Gate_GeometricMean_LogCancellationWithinTolerance()
    {
        // Canceling blocks in the logarithms' domain: the value 1e300 contributes a
        // logarithm near 690, a run of values exp(3e-14) contributes logarithms near 3e-14
        // - below the spacing of 690, so a plain fold drops every one - and 1e-300
        // contributes the opposite large term. The exact log sum is set by the small terms.
        // The compensated fold keeps them; at the readout the difference between the folds
        // divides by the count, so this gate pins the fold to the reference and catches a
        // broken pairing, without claiming to punish a missing correction.
        var xs = new List<double>();
        for (var b = 0; b < 3; b++)
        {
            xs.Add(1e300);
            for (var i = 0; i < 25; i++) xs.Add(Math.Exp(3e-14));
            xs.Add(1e-300);
        }

        var reference = PropertyHelpers.GeometricMeanReference(xs);
        var stat = new RunningStatistics.GeometricMean();
        for (var i = 0; i < xs.Count; i++) stat.Fit(xs[i]);
        Assert.True(PropertyHelpers.Within(reference, stat.Value, 1e-8),
                    $"canceling log blocks: {PropertyHelpers.Describe("value", reference, stat.Value)}");
        Assert.Equal(xs.Count, stat.Nobs);
    }

    [Fact]
    public void Gate_GeometricMean_WeightedEqualsLoop()
    {
        // Fit(value, count) must read the same geometric mean as count single fits and the
        // same as the reference, at every magnitude a positive stream can carry. The weighted
        // fold spends one logarithm times the count, so the agreement is to the summation's,
        // not to the last bit.
        const long count = 10_003;
        foreach (var value in new[] { 2.5, Math.Exp(0.5), 1e300, 1e-300 })
        {
            var loop = new RunningStatistics.GeometricMean();
            for (var k = 0L; k < count; k++) loop.Fit(value);

            var weighted = new RunningStatistics.GeometricMean();
            weighted.Fit(value, count);

            var reference = PropertyHelpers.GeometricMeanReference(PropertyHelpers.Constant((int)count, value));
            Assert.True(PropertyHelpers.Within(reference, loop.Value, 1e-8),
                        $"loop vs reference for {value}: {PropertyHelpers.Describe("loop", reference, loop.Value)}");
            Assert.True(PropertyHelpers.Within(reference, weighted.Value, 1e-8),
                        $"weighted vs reference for {value}: {PropertyHelpers.Describe("weighted", reference, weighted.Value)}");
        }
    }

    [Fact]
    public void Gate_GeometricMean_BatchEqualsLoop()
    {
        // One batch call must read the same geometric mean as the loop of single fits it
        // replaces, within the usual margin: the fused fold carries its own correction, so
        // the two routes agree to the summation's, not to the last bit. The unchecked
        // route's arithmetic is the checked batch's with the per-observation checks taken
        // out, so it commits the same bits.
        foreach (var xs in new List<List<double>>
        {
            PropertyHelpers.UniformUnit(1000, 11251129L),
            PropertyHelpers.OffsetSpread(1000, 1e9, 3.0, 33251130L),
        })
        {
            var reference = PropertyHelpers.GeometricMeanReference(xs);

            var loop = new RunningStatistics.GeometricMean();
            for (var i = 0; i < xs.Count; i++) loop.Fit(xs[i]);

            var batch = new RunningStatistics.GeometricMean();
            batch.Fit(xs);

            Assert.True(PropertyHelpers.Within(reference, loop.Value, 1e-8),
                        $"loop vs reference: {PropertyHelpers.Describe("loop", reference, loop.Value)}");
            Assert.True(PropertyHelpers.Within(reference, batch.Value, 1e-8),
                        $"batch vs reference: {PropertyHelpers.Describe("batch", reference, batch.Value)}");

            var uncheckedStat = new RunningStatistics.GeometricMean();
            uncheckedStat.UncheckedFit(xs);
            Assert.Equal(batch.Nobs, uncheckedStat.Nobs);
            Assert.Equal(batch.Value, uncheckedStat.Value);
        }
    }

    [Fact]
    public void Gate_GeometricMean_DegeneratePaths()
    {
        // Nothing fitted reads NaN, the house rule for a double readout of too few
        // observations; Reset takes a fitted statistic back to exactly that state.
        var stat = new RunningStatistics.GeometricMean();
        stat.Fit(3.0);
        stat.Fit(4.0);
        stat.Reset();
        Assert.Equal(0, stat.Nobs);
        Assert.True(double.IsNaN(stat.Value));

        // Constant data reads the reference at every magnitude: large, small, around one.
        foreach (var c in new[] { 2.5, 1e300, 1e-300, 1.0 })
        {
            var xs = PropertyHelpers.Constant(1000, c);
            var reference = PropertyHelpers.GeometricMeanReference(xs);
            var filled = new RunningStatistics.GeometricMean();
            filled.Fit(xs);
            Assert.True(PropertyHelpers.Within(reference, filled.Value, 1e-8),
                        $"constant {c}: {PropertyHelpers.Describe("value", reference, filled.Value)}");
        }

        // A zero observation is not rejected: Math.Log(0) is negative infinity, so the
        // readout reports the geometric mean of a stream holding a zero as zero - its true
        // value, and exact here because exp of a negative infinity is exactly zero.
        var withZero = new RunningStatistics.GeometricMean();
        withZero.Fit(5.0);
        withZero.Fit(0.0);
        withZero.Fit(7.0);
        Assert.Equal(0.0, withZero.Value);

        // A negative observation is not rejected either: Math.Log of a negative value is
        // NaN, so the readout becomes NaN. Fit applies the same validation as the other
        // numeric statistics - only NaN and infinity are rejected.
        var withNegative = new RunningStatistics.GeometricMean();
        withNegative.Fit(5.0);
        withNegative.Fit(-2.0);
        Assert.True(double.IsNaN(withNegative.Value), "a negative observation reads the mean as NaN, it does not throw in Fit");

        // A clone reads state equivalent to the original: the base Clone folds the source
        // into a fresh statistic through the exact merge, so both readouts are identical
        // bits, not merely close.
        var source = new RunningStatistics.GeometricMean();
        source.Fit(PropertyHelpers.OffsetSpread(50, 1e9, 7.0, 20251129L));
        var clone = source.Clone();
        Assert.Equal(source.Nobs, clone.Nobs);
        Assert.Equal(source.Value, clone.Value);

        // An empty merge is an identity on both sides.
        var filled2 = new RunningStatistics.GeometricMean();
        filled2.Fit(2.5, 4);
        var before = filled2.Value;
        var empty = new RunningStatistics.GeometricMean();
        filled2.Merge(empty);
        Assert.Equal(before, filled2.Value);
        empty.Merge(filled2);
        Assert.Equal(4, empty.Nobs);
        Assert.Equal(filled2.Value, empty.Value);

        // A zero-count unchecked fit is a no-op even when the value is zero: the
        // logarithm is never taken, so the state keeps its readout.
        var zeroCount = new RunningStatistics.GeometricMean();
        zeroCount.Fit(2.5);
        var beforeZeroCount = zeroCount.Value;
        zeroCount.UncheckedFit(0.0, 0);
        Assert.Equal(1, zeroCount.Nobs);
        Assert.Equal(beforeZeroCount, zeroCount.Value);
    }

    [Fact]
    public void Gate_GeometricMean_ExtremeMagnitudesNoProductOverflow()
    {
        // A thousand values of 1e300: the running product of that stream is positive
        // infinity after a handful of factors, and a thousand values of 1e-300 underflow
        // the product to zero, yet the log-space state reads each stream's mean back as
        // the value itself, and an alternating stream of the two magnitudes reads the
        // geometric mean near one.
        const int n = 1000;
        foreach (var magnitude in new[] { 1e300, 1e-300 })
        {
            var reference = PropertyHelpers.GeometricMeanReference(PropertyHelpers.Constant(n, magnitude));

            var naiveProduct = 1.0;
            for (var i = 0; i < n; i++) naiveProduct *= magnitude;
            Assert.True(!double.IsFinite(naiveProduct) || naiveProduct == 0.0,
                        $"the naive product route leaves double range for {magnitude}");

            var stat = new RunningStatistics.GeometricMean();
            stat.Fit(magnitude, n);
            Assert.True(double.IsFinite(stat.Value),
                        $"log-space readout stays in range where the product does not: {PropertyHelpers.Describe("value", reference, stat.Value)}");
            Assert.True(PropertyHelpers.Within(reference, stat.Value, 1e-8),
                        $"constant {magnitude}: {PropertyHelpers.Describe("value", reference, stat.Value)}");
        }

        var alternator = new RunningStatistics.GeometricMean();
        for (var i = 0; i < 500; i++)
        {
            alternator.Fit(1e300);
            alternator.Fit(1e-300);
        }

        var alternating = new List<double>();
        for (var i = 0; i < 500; i++)
        {
            alternating.Add(1e300);
            alternating.Add(1e-300);
        }

        var altReference = PropertyHelpers.GeometricMeanReference(alternating);
        Assert.True(PropertyHelpers.Within(altReference, alternator.Value, 1e-8),
                    $"alternating magnitudes: {PropertyHelpers.Describe("value", altReference, alternator.Value)}");
    }

    [Fact]
    public void Gate_GeometricMean_MergeAssociativity()
    {
        // (a merged with b) merged with c must equal a merged with (b merged with c), and
        // both must equal the reference of the three chunks together. A merge is exact at
        // the state level - counts add and logarithm sums add - so the margin is the flat
        // one the readouts' own summation needs; the raw-value condition number of the
        // chunks does not enter, because the state sums logarithms.
        const int n = 100;
        for (var d = 0; d <= 8; d++)
        {
            var chunkA = PropertyHelpers.KappaStream(n, Math.Pow(10.0, d), 11251128 + d);
            var chunkB = PropertyHelpers.KappaStream(n, Math.Pow(10.0, d), 33251129 + d);
            var chunkC = PropertyHelpers.KappaStream(n, Math.Pow(10.0, d), 55251131 + d);

            var all = new List<double>();
            foreach (var v in chunkA) all.Add(v);
            foreach (var v in chunkB) all.Add(v);
            foreach (var v in chunkC) all.Add(v);
            var reference = PropertyHelpers.GeometricMeanReference(all);

            var a = new RunningStatistics.GeometricMean();
            var b = new RunningStatistics.GeometricMean();
            var c = new RunningStatistics.GeometricMean();
            foreach (var v in chunkA) a.Fit(v);
            foreach (var v in chunkB) b.Fit(v);
            foreach (var v in chunkC) c.Fit(v);

            var g1 = a.Clone();
            g1.Merge(b);
            g1.Merge(c);

            var bc = b.Clone();
            bc.Merge(c);
            var g2 = a.Clone();
            g2.Merge(bc);

            Assert.True(PropertyHelpers.Within(reference, g1.Value, 1e-8), PropertyHelpers.Describe("(a+b)+c vs reference", reference, g1.Value));
            Assert.True(PropertyHelpers.Within(reference, g2.Value, 1e-8), PropertyHelpers.Describe("a+(b+c) vs reference", reference, g2.Value));
            Assert.True(PropertyHelpers.Within(g1.Value, g2.Value, 1e-8), PropertyHelpers.Describe("(a+b)+c vs a+(b+c)", g1.Value, g2.Value));
        }
    }

    [Fact]
    public void Gate_GeometricMean_MergeCommutativity()
    {
        // The same merge contract in the other order: a,b,c against c,b,a.
        const int n = 100;
        for (var d = 0; d <= 8; d++)
        {
            var chunkA = PropertyHelpers.KappaStream(n, Math.Pow(10.0, d), 22251138 + d);
            var chunkB = PropertyHelpers.KappaStream(n, Math.Pow(10.0, d), 44251139 + d);
            var chunkC = PropertyHelpers.KappaStream(n, Math.Pow(10.0, d), 66251141 + d);

            var all = new List<double>();
            foreach (var v in chunkA) all.Add(v);
            foreach (var v in chunkB) all.Add(v);
            foreach (var v in chunkC) all.Add(v);
            var reference = PropertyHelpers.GeometricMeanReference(all);

            var a = new RunningStatistics.GeometricMean();
            var b = new RunningStatistics.GeometricMean();
            var c = new RunningStatistics.GeometricMean();
            foreach (var v in chunkA) a.Fit(v);
            foreach (var v in chunkB) b.Fit(v);
            foreach (var v in chunkC) c.Fit(v);

            var g1 = a.Clone();
            g1.Merge(b);
            g1.Merge(c);

            var g3 = c.Clone();
            g3.Merge(b);
            g3.Merge(a);

            Assert.True(PropertyHelpers.Within(reference, g1.Value, 1e-8), PropertyHelpers.Describe("a+b+c vs reference", reference, g1.Value));
            Assert.True(PropertyHelpers.Within(reference, g3.Value, 1e-8), PropertyHelpers.Describe("c+b+a vs reference", reference, g3.Value));
            Assert.True(PropertyHelpers.Within(g1.Value, g3.Value, 1e-8), PropertyHelpers.Describe("a+b+c vs c+b+a", g1.Value, g3.Value));
        }
    }
}
