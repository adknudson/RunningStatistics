using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.Cauchy;

public partial class TestCauchy
{
    // Every sample fact below draws through the seeded PropertyHelpers stream, so a
    // failing fact reproduces exactly. Inverse-Cauchy sampling: the quantile function
    // x0 + scale * tan(pi(p - 0.5)) maps a uniform draw back onto the stream, so the
    // transform makes exact Cauchy samples, never an unseeded global generator.
    private static List<double> CauchySample(int n, double location, double scale, long seed)
    {
        var xs = new List<double>(n);
        foreach (var u in PropertyHelpers.UniformUnit(n, seed))
        {
            xs.Add(location + scale * Math.Tan(Math.PI * (u - 0.5)));
        }

        return xs;
    }

    // Two-pass reference quantile: sort a copy, then interpolate the order statistics
    // at the queried probability. This is the same reference the empirical-CDF gates
    // use for their merge facts.
    private static double SortedQuantile(List<double> values, double p)
    {
        var sorted = values.ToArray();
        Array.Sort(sorted);
        var h = (sorted.Length - 1) * p;
        var lo = (int)Math.Floor(h);
        var hi = Math.Min(lo + 1, sorted.Length - 1);
        return sorted[lo] + (h - lo) * (sorted[hi] - sorted[lo]);
    }

    [Fact]
    public void Gate_CauchyConstructor_RejectsInvalidBins()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.Cauchy(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.Cauchy(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.Cauchy(1));
    }

    [Fact]
    public void Gate_CauchyFit_RejectsNaNAndInfinity()
    {
        RunningStatistics.Cauchy stat = new(20);
        Assert.Throws<ArgumentException>(() => stat.Fit(double.NaN));
        Assert.Throws<ArgumentException>(() => stat.Fit(double.PositiveInfinity));
        Assert.Throws<ArgumentException>(() => stat.Fit(double.NegativeInfinity));

        // The count overload rejects a negative count too, and the rejection leaves the
        // statistic exactly as it was, the all-or-nothing Fit promise.
        stat.Fit(1.0, 5);
        Assert.Equal(5, stat.Nobs);
        Assert.Throws<ArgumentOutOfRangeException>(() => stat.Fit(2.0, -1));
        Assert.Equal(5, stat.Nobs);
    }

    // The accuracy gate for the estimator itself. Fitted Location and Scale must match
    // both the two-pass quantile reference computed from the very same seeded sample
    // and the theory constants of the distribution the sample was drawn from. The
    // tolerances follow the estimator's own noise budget: for n = 100_000 the
    // sampling standard error of the median is about 5e-3 scales and of the half
    // interquartile range about 6e-3 scales, and the binned window blend adds
    // noise of the same order. An 0.08-scale budget leaves a three-fold margin; a
    // red band means the estimator, not the noise, went wrong.
    [Fact]
    public void Gate_CauchySampleLocationScaleMatchQuantileReference()
    {
        var shapes = new[] { (0.0, 1.0, 20261221L), (12.5, 3.7, 20261222L), (-1000.0, 0.25, 20261223L) };
        foreach (var (x0, scale, seed) in shapes)
        {
            var xs = CauchySample(100_000, x0, scale, seed);
            RunningStatistics.Cauchy stat = new();
            for (var i = 0; i < xs.Count; i++)
            {
                stat.Fit(xs[i]);
            }

            Assert.Equal(100_000, stat.Nobs);

            // Reference 1: the quantiles of this very sample, two passes.
            var refLocation = SortedQuantile(xs, 0.5);
            var refScale = 0.5 * (SortedQuantile(xs, 0.75) - SortedQuantile(xs, 0.25));
            Assert.True(PropertyHelpers.WithinAbsolute(refLocation, stat.Location, 0.05 * scale),
                        PropertyHelpers.Describe($"Location vs the sample's median at (x0, scale) ({x0}, {scale})", refLocation, stat.Location));
            Assert.True(PropertyHelpers.WithinAbsolute(refScale, stat.Scale, 0.05 * scale),
                        PropertyHelpers.Describe($"Scale vs the sample's half interquartile range at (x0, scale) ({x0}, {scale})", refScale, stat.Scale));

            // Reference 2: the theory constants of the distribution the sample came from.
            Assert.True(PropertyHelpers.WithinAbsolute(x0, stat.Location, 0.08 * scale),
                        PropertyHelpers.Describe($"Location vs theory x0 at (x0, scale) ({x0}, {scale})", x0, stat.Location));
            Assert.True(PropertyHelpers.WithinAbsolute(scale, stat.Scale, 0.08 * scale),
                        PropertyHelpers.Describe($"Scale vs theory scale at (x0, scale) ({x0}, {scale})", scale, stat.Scale));
        }
    }

    // The distribution surface against the analytic Cauchy values of a seeded
    // Cauchy(0,1) stream. The fitted parameters carry about 1% of a scale of
    // sampling noise, so the surface inherits noise of that order: 5% relative on
    // the density and 0.02 absolute on probability. A red band means the fitted
    // parameters or the surface formulas are wrong, not that the sample wobbled.
    [Fact]
    public void Gate_CauchyPdfCdfMatchTheoryValues()
    {
        var xs = CauchySample(100_000, 0.0, 1.0, 20261224L);
        RunningStatistics.Cauchy stat = new();
        for (var i = 0; i < xs.Count; i++)
        {
            stat.Fit(xs[i]);
        }

        foreach (var x in new[] { -2.0, -1.0, 0.0, 1.0, 2.0 })
        {
            // Standard Cauchy density and CDF at x: the location is 0, the scale is 1.
            var pdfTheory = 1.0 / (Math.PI * (1.0 + x * x));
            var cdfTheory = 0.5 + Math.Atan(x) / Math.PI;
            Assert.True(PropertyHelpers.Within(pdfTheory, stat.Pdf(x), 0.05),
                        PropertyHelpers.Describe($"Pdf at x {x}", pdfTheory, stat.Pdf(x)));
            Assert.True(PropertyHelpers.WithinAbsolute(cdfTheory, stat.Cdf(x), 0.02),
                        PropertyHelpers.Describe($"Cdf at x {x}", cdfTheory, stat.Cdf(x)));
        }

        // The quantile surface against its theory constant tan(pi(p - 0.5)).
        foreach (var p in new[] { 0.1, 0.25, 0.5, 0.75, 0.9 })
        {
            var qTheory = Math.Tan(Math.PI * (p - 0.5));
            Assert.True(PropertyHelpers.WithinAbsolute(qTheory, stat.Quantile(p), 0.05),
                        PropertyHelpers.Describe($"Quantile at p {p}", qTheory, stat.Quantile(p)));
        }
    }

    // Cauchy's own Quantile and Cdf are exact inverses of one closed form:
    // atan(tan(theta)) returns theta for theta in (-pi/2, pi/2). The round trip is
    // a property of the surface itself, independent of the fitted parameters, so
    // the budget is pure floating-point noise, not sampling noise.
    [Fact]
    public void Gate_CauchyCdfInversesQuantileRoundTrip()
    {
        var stat = new RunningStatistics.Cauchy();
        foreach (var x in CauchySample(500, 0.0, 1.0, 20261225L))
        {
            stat.Fit(x);
        }

        Assert.True(stat.Nobs >= stat.NumBins, $"the round trip needs a full flush, got Nobs {stat.Nobs} below bins {stat.NumBins}");

        foreach (var p in new[] { 0.05, 0.1, 0.25, 0.5, 0.75, 0.9, 0.95 })
        {
            var trip = stat.Cdf(stat.Quantile(p));
            Assert.True(PropertyHelpers.WithinAbsolute(p, trip, 1e-9),
                        PropertyHelpers.Describe($"round trip Cdf(Quantile({p}))", p, trip));
        }
    }

    // Bitwise gate for the batched weighted fit, mirroring the empirical-CDF gate of
    // the same name. Cauchy delegates the weighted route to the carried empirical CDF
    // unchanged, so the replay equivalence must hold bit for bit, readouts included.
    [Fact]
    public void Gate_CauchyFitValueCountBitwiseEqualsReplayBinsSweep()
    {
        foreach (var bins in new[] { 2, 7, 25, 200 })
        {
            var values = PropertyHelpers.UniformUnit(12, 20261226L + bins);
            RunningStatistics.Cauchy weighted = new(bins);
            RunningStatistics.Cauchy replay = new(bins);

            for (var w = 0; w < bins + 3; w++)
            {
                var warm = values[w % values.Count];
                weighted.Fit(warm);
                replay.Fit(warm);
            }

            var countSet = new long[] { 0, 1, bins - 1, bins, bins + 1, 2L * bins, 10L * bins + 3 };
            for (var i = 0; i < values.Count; i++)
            {
                var value = values[i];
                var count = countSet[i % countSet.Length];
                weighted.Fit(value, count);
                for (var k = 0L; k < count; k++)
                {
                    replay.Fit(value);
                }

                Assert.Equal(replay.Nobs, weighted.Nobs);
                Assert.Equal(replay.Location, weighted.Location);
                Assert.Equal(replay.Scale, weighted.Scale);
                foreach (var p in new[] { 0.05, 0.1, 0.25, 0.5, 0.75, 0.9, 0.95 })
                {
                    Assert.Equal(replay.Quantile(p), weighted.Quantile(p));
                }

                foreach (var x in new[] { 0.1, 0.25, 0.5, 0.75, 0.9 })
                {
                    Assert.Equal(replay.Cdf(x), weighted.Cdf(x));
                }

                Assert.Equal(
                    replay.ToString().Substring(replay.ToString().IndexOf('(')),
                    weighted.ToString().Substring(weighted.ToString().IndexOf('(')));
            }
        }
    }

    // The collection routes fold into a fresh copy and merge that copy into an empty
    // receiver, and the empirical-CDF merge into an empty receiver is bitwise exact,
    // so the batch must end bit-for-bit on the looped state, readouts included.
    [Fact]
    public void Gate_CauchyFitIterableEqualsLoopedBitwise()
    {
        var values = CauchySample(1000, 3.0, 2.0, 20261227L);
        var pairs = new List<KeyValuePair<double, long>>(values.Count);
        foreach (var v in values)
        {
            pairs.Add(new(v, 1L));
        }

        RunningStatistics.Cauchy batched = new(40);
        RunningStatistics.Cauchy pairBatched = new(40);
        RunningStatistics.Cauchy looped = new(40);

        batched.Fit(values);
        pairBatched.Fit(pairs);
        for (var i = 0; i < values.Count; i++)
        {
            looped.Fit(values[i]);
        }

        Assert.Equal(looped.Nobs, batched.Nobs);
        Assert.Equal(looped.Nobs, pairBatched.Nobs);
        Assert.Equal(looped.Location, batched.Location);
        Assert.Equal(looped.Location, pairBatched.Location);
        Assert.Equal(looped.Scale, batched.Scale);
        Assert.Equal(looped.Scale, pairBatched.Scale);
        foreach (var p in new[] { 0.25, 0.5, 0.75 })
        {
            Assert.Equal(looped.Quantile(p), batched.Quantile(p));
            Assert.Equal(looped.Quantile(p), pairBatched.Quantile(p));
        }

        foreach (var x in new[] { 0.0, 3.0, 6.0 })
        {
            Assert.Equal(looped.Cdf(x), batched.Cdf(x));
            Assert.Equal(looped.Cdf(x), pairBatched.Cdf(x));
        }
    }

    // A statistic of the first half merged with one of the second half must read
    // like one statistic fitted with the whole stream. The merge is exact in
    // design, but the blend history differs from a sequential run, so the
    // comparison is tolerant, the way the empirical-CDF merge gate is.
    [Fact]
    public void Gate_CauchyMergePartsEqualsAll()
    {
        var xs = CauchySample(60_000, 0.0, 2.0, 20261228L);
        RunningStatistics.Cauchy first = new();
        RunningStatistics.Cauchy second = new();
        RunningStatistics.Cauchy all = new();

        var half = xs.Count / 2;
        for (var i = 0; i < half; i++)
        {
            first.Fit(xs[i]);
        }

        for (var i = half; i < xs.Count; i++)
        {
            second.Fit(xs[i]);
        }

        for (var i = 0; i < xs.Count; i++)
        {
            all.Fit(xs[i]);
        }

        first.Merge(second);

        Assert.Equal(all.Nobs, first.Nobs);
        Assert.True(PropertyHelpers.WithinAbsolute(all.Location, first.Location, 0.1),
                    PropertyHelpers.Describe("merged Location vs all-fitted Location", all.Location, first.Location));
        Assert.True(PropertyHelpers.WithinAbsolute(all.Scale, first.Scale, 0.1),
                    PropertyHelpers.Describe("merged Scale vs all-fitted Scale", all.Scale, first.Scale));
    }

    [Fact]
    public void Gate_CauchyMergeRejectsMismatchedBinsStateUntouched()
    {
        RunningStatistics.Cauchy small = new(10);
        RunningStatistics.Cauchy wide = new(20);
        foreach (var v in CauchySample(25, 0.0, 1.0, 20261229L))
        {
            small.Fit(v);
        }

        foreach (var v in CauchySample(30, 0.0, 1.0, 20261230L))
        {
            wide.Fit(v);
        }

        // The readouts answer before the throw, so the post-throw comparison is
        // between two numbers that mean something.
        var locationBefore = small.Location;
        Assert.True(!double.IsNaN(locationBefore), "the small statistic must be filled before the merge attempt");

        Assert.Throws<ArgumentException>(() => small.Merge(wide));

        // The shape check runs before any state is touched, so the rejected merge
        // leaves both statistics exactly as they were.
        Assert.Equal(25, small.Nobs);
        Assert.Equal(30, wide.Nobs);
        Assert.Equal(locationBefore, small.Location);
    }

    // Opt-in approximate merge. Same bin counts must cost nothing: the route
    // delegates to the exact merge, so the states stay bit-for-bit equal.
    [Fact]
    public void Gate_CauchyInexactMergeSameBinsEqualsMergeExactly()
    {
        var values = CauchySample(60, 0.0, 1.0, 20261231L);
        var more = CauchySample(45, 0.0, 1.0, 20261232L);

        RunningStatistics.Cauchy exact = new(10);
        RunningStatistics.Cauchy inexact = new(10);
        RunningStatistics.Cauchy source = new(10);
        foreach (var v in more)
        {
            source.Fit(v);
        }

        foreach (var v in values)
        {
            exact.Fit(v);
            inexact.Fit(v);
        }

        exact.Merge(source);
        inexact.InexactMerge(source);

        Assert.Equal(inexact.Nobs, exact.Nobs);
        Assert.Equal(inexact.Location, exact.Location);
        Assert.Equal(inexact.Scale, exact.Scale);
        foreach (var p in new[] { 0.05, 0.25, 0.5, 0.75, 0.95 })
        {
            Assert.Equal(inexact.Quantile(p), exact.Quantile(p));
        }

        foreach (var x in new[] { 0.1, 0.5, 0.9 })
        {
            Assert.Equal(inexact.Cdf(x), exact.Cdf(x));
        }

        Assert.Equal(inexact.ToString(), exact.ToString());
    }

    // Conservation budget for the approximate merge. The merged statistic keeps
    // exact counts, and its readouts are built from quantile blends, so each
    // readout must stay within one window position of the reference: a statistic
    // of the receiver's own bin count fitted with every observation at once.
    [Fact]
    public void Gate_CauchyInexactMergeMismatchedBinsWithinReference()
    {
        var shapes = new[] { (10, 25), (25, 10), (7, 60), (200, 20) };
        var seed = 0;
        foreach (var (receiverBins, sourceBins) in shapes)
        {
            // Uniform stream data on [0,1): the Cauchy fit reads its quantiles, so
            // the window-resolution budget in stream units applies, the same budget
            // the empirical-CDF merge gate holds for its quantile readouts.
            var receiverData = PropertyHelpers.UniformUnit(receiverBins * 10 + 5, 20261301L + seed);
            var sourceData = PropertyHelpers.UniformUnit(sourceBins * 10 + 3, 20261302L + seed);
            seed++;

            RunningStatistics.Cauchy receiver = new(receiverBins);
            foreach (var v in receiverData)
            {
                receiver.Fit(v);
            }

            RunningStatistics.Cauchy source = new(sourceBins);
            foreach (var v in sourceData)
            {
                source.Fit(v);
            }

            var expectedNobs = receiver.Nobs + source.Nobs;

            receiver.InexactMerge(source);

            Assert.Equal(expectedNobs, receiver.Nobs);
            Assert.Equal(sourceBins * 10 + 3, source.Nobs);

            RunningStatistics.Cauchy reference = new(receiverBins);
            foreach (var v in receiverData)
            {
                reference.Fit(v);
            }

            foreach (var v in sourceData)
            {
                reference.Fit(v);
            }

            var budget = 1.0 / (receiverBins + 2.0);
            Assert.True(PropertyHelpers.WithinAbsolute(reference.Location, receiver.Location, budget),
                        PropertyHelpers.Describe(
                            $"merged Location off the reference at bins {receiverBins} over {sourceBins}",
                            reference.Location,
                            receiver.Location));
            Assert.True(PropertyHelpers.WithinAbsolute(reference.Scale, receiver.Scale, budget),
                        PropertyHelpers.Describe(
                            $"merged Scale off the reference at bins {receiverBins} over {sourceBins}",
                            reference.Scale,
                            receiver.Scale));
        }
    }

    // Cauchy.Merge delegates to EmpiricalCdf.Merge. The merge must match a
    // sequentially fitted Cauchy when the source's tail closes the receiver's window
    // before the tail ends: 10 bins, 13 observations in the receiver, 9 in the source.
    [Fact]
    public void Gate_CauchyMergeReplayFlushUsesRunningCount()
    {
        const int bins = 10;
        RunningStatistics.Cauchy sequential = new(bins);
        RunningStatistics.Cauchy first = new(bins);
        RunningStatistics.Cauchy second = new(bins);

        for (var v = 1; v <= 22; v++)
        {
            sequential.Fit(v);
            if (v <= 13) first.Fit(v);
            else second.Fit(v);
        }

        first.Merge(second);

        Assert.Equal(22, first.Nobs);
        Utils.AssertIsApproximate(10.5, sequential.Location, 0);
        Utils.AssertIsApproximate(sequential.Location, first.Location, 0);
    }

    // Cauchy.InexactMerge delegates to EmpiricalCdf.InexactMerge. The 20-bin source
    // has a 19-value tail, so the replay closes two windows. Each flush must use the
    // count reached at that flush, 40 and 50, not the final count 52.
    [Fact]
    public void Gate_CauchyInexactMergeReplayFlushUsesRunningCount()
    {
        RunningStatistics.Cauchy receiver = new(10);
        for (var v = 1; v <= 13; v++)
        {
            receiver.Fit(v);
        }

        RunningStatistics.Cauchy source = new(20);
        for (var v = 101; v <= 139; v++)
        {
            source.Fit(v);
        }

        receiver.InexactMerge(source);

        Assert.Equal(52, receiver.Nobs);
        Utils.AssertIsApproximate(96.3, receiver.Location, 1e-9);
        Utils.AssertIsApproximate(14.45, receiver.Scale, 1e-9);
    }

    // The receiver's partial window must survive a Cauchy.InexactMerge whose source
    // has a flushed count that is not a multiple of the receiver's bin count. The
    // receiver's 10-bin stream leaves 3 partial observations and the 6-bin source
    // has 18 flushed observations plus 2 in its tail, so the cursor must end at
    // slot 5 and five more fits must close the window.
    [Fact]
    public void Gate_CauchyInexactMergeReplayStartsAtReceiverWindowPosition()
    {
        RunningStatistics.Cauchy receiver = new(10);
        for (var v = 1; v <= 13; v++)
        {
            receiver.Fit(v);
        }

        RunningStatistics.Cauchy source = new(6);
        for (var v = 101; v <= 120; v++)
        {
            source.Fit(v);
        }

        receiver.InexactMerge(source);

        Assert.Equal(33, receiver.Nobs);
        var before = receiver.Location;
        Utils.AssertIsApproximate(72.35714285714286, before, 1e-9);

        for (var v = 1001; v <= 1005; v++)
        {
            receiver.Fit(v);
        }

        Assert.Equal(38, receiver.Nobs);
        var after = receiver.Location;
        Assert.True(after > 150,
                    PropertyHelpers.Describe("the replayed cursor must let five fits close the window", before, after));
    }

    // An object produced by a mismatched-bin Cauchy.InexactMerge can have a cursor that
    // differs from Nobs % NumBins. When it is later the source of a Cauchy.Merge, its
    // tail length must come from its cursor, not from Nobs % NumBins.
    [Fact]
    public void Gate_CauchyInexactMergeResultAsSourceKeepsItsTail()
    {
        RunningStatistics.Cauchy a = new(10);
        for (var v = 1; v <= 13; v++)
        {
            a.Fit(v);
        }

        RunningStatistics.Cauchy b = new(6);
        for (var v = 101; v <= 120; v++)
        {
            b.Fit(v);
        }

        a.InexactMerge(b);

        RunningStatistics.Cauchy copy = new(10);
        copy.Merge(a);
        Assert.Equal(33, copy.Nobs);

        for (var v = 1001; v <= 1005; v++)
        {
            a.Fit(v);
            copy.Fit(v);
        }

        Assert.Equal(38, copy.Nobs);
        Utils.AssertIsApproximate(a.Location, copy.Location, 0);
    }

    // When the inexact result is later the receiver of a Cauchy.Merge, its flushed count
    // must come from its total minus its cursor. The receiver's 33 observations include
    // a 5-value partial window, so 28 observations are flushed and the 10 new flushed
    // values blend with weight 10 / 38.
    [Fact]
    public void Gate_CauchyInexactMergeResultAsReceiverUsesCursorForFlushedCount()
    {
        RunningStatistics.Cauchy receiver = new(10);
        for (var v = 1; v <= 13; v++)
        {
            receiver.Fit(v);
        }

        RunningStatistics.Cauchy source = new(6);
        for (var v = 101; v <= 120; v++)
        {
            source.Fit(v);
        }

        receiver.InexactMerge(source);

        RunningStatistics.Cauchy more = new(10);
        for (var v = 1001; v <= 1010; v++)
        {
            more.Fit(v);
        }

        receiver.Merge(more);

        Assert.Equal(43, receiver.Nobs);
        Utils.AssertIsApproximate(317.92105263157896, receiver.Location, 1e-9);
        Utils.AssertIsApproximate(2.2763157894737, receiver.Scale, 1e-9);
    }

    // The numeric convention: too few observations read NaN, they do not throw.
    // Under a full flush the location, the scale and the whole distribution
    // surface follow the undefined quantiles through their NaN. A NaN query on
    // the surface propagates too, the distribution-class convention, unlike the
    // empirical CDF's query guard.
    [Fact]
    public void Gate_CauchySmallBufferReadoutsNaN()
    {
        RunningStatistics.Cauchy stat = new(10);
        for (var v = 1.0; v <= 9.0; v++)
        {
            stat.Fit(v);
        }

        Assert.Equal(9, stat.Nobs);
        Assert.True(double.IsNaN(stat.Location), "the location must read NaN below a full flush");
        Assert.True(double.IsNaN(stat.Scale), "the scale must read NaN below a full flush");
        Assert.True(double.IsNaN(stat.Quantile(0.25)), "the quantile must read NaN below a full flush");
        Assert.True(double.IsNaN(stat.Quantile(0.0)), "the quantile at 0 must read NaN below a full flush");
        Assert.True(double.IsNaN(stat.Quantile(1.0)), "the quantile at 1 must read NaN below a full flush");
        Assert.True(double.IsNaN(stat.Cdf(5.0)), "the Cdf must read NaN below a full flush");
        Assert.True(double.IsNaN(stat.Pdf(5.0)), "the Pdf must read NaN below a full flush");
        Assert.True(double.IsNaN(stat.Cdf(double.NaN)), "a NaN query propagates NaN, the distribution-surface convention");

        // The probability-range check runs before the count guard, so an
        // impossible probability reports its own error even on a small buffer.
        Assert.Throws<ArgumentOutOfRangeException>(() => stat.Quantile(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => stat.Quantile(1.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => stat.Quantile(double.NaN));

        // One observation alone, in a statistic of the default bin count, reads
        // NaN everywhere too: an estimator this young answers nothing.
        RunningStatistics.Cauchy single = new();
        single.Fit(3.0);
        Assert.True(double.IsNaN(single.Location));
        Assert.True(double.IsNaN(single.Scale));
        Assert.True(double.IsNaN(single.Cdf(3.0)));
    }

    // The exact transition between reading NaN and answering, pinned on a small
    // bin count. Under a full flush the surface reads NaN; at exactly one full
    // flush the first blend fires with weight one, the bins hold the sorted
    // sample, and the window interpolates the quantiles exactly. For bins 4 and
    // the sample 1 through 4 the window is min, sorted bins, max: 1, 1, 2, 3,
    // 4, 4. The queried probabilities land at window positions (NumBins + 1) p:
    // the median at position 2.5 sits between the bins holding 2 and 3, the 0.75
    // quantile at 3.75 between 3 and 4, the 0.25 quantile at 1.25 between 1 and
    // 2, so the location is 2.5 and the scale half of 3.75 - 1.25.
    [Fact]
    public void Gate_CauchyExactlyNumBinsSucceeds()
    {
        RunningStatistics.Cauchy stat = new(4);
        foreach (var v in new[] { 3.0, 1.0, 4.0 })
        {
            stat.Fit(v);
        }

        Assert.True(double.IsNaN(stat.Location), "one short of a full flush still reads NaN");
        Assert.True(double.IsNaN(stat.Scale), "one short of a full flush still reads NaN");

        stat.Fit(2.0);
        Assert.Equal(4, stat.Nobs);

        Assert.True(!double.IsNaN(stat.Location), "a full flush must answer");
        Utils.AssertIsApproximate(2.5, stat.Location, 0);
        Utils.AssertIsApproximate(1.25, stat.Scale, 0);
        Utils.AssertIsApproximate(3.75, stat.Quantile(0.75), 0);
        Utils.AssertIsApproximate(1.25, stat.Quantile(0.25), 0);
        Utils.AssertIsApproximate(2.5, stat.Quantile(0.5), 0);
        Assert.Equal(0.5, stat.Cdf(2.5));
    }

    // Reset clears the observations and the carried empirical CDF's buffers but
    // leaves the bin count alone, so a refit replays exactly the flush history
    // a fresh statistic of the same bin count builds: bit-for-bit readouts.
    [Fact]
    public void Gate_CauchyResetPreservesBinsRefitsIdentically()
    {
        var values = PropertyHelpers.UniformUnit(1000, 20261303L);

        RunningStatistics.Cauchy reset = new(20);
        foreach (var v in values)
        {
            reset.Fit(v);
        }

        Assert.Equal(1000, reset.Nobs);
        reset.Reset();
        Assert.Equal(0, reset.Nobs);
        Assert.Equal(20, reset.NumBins);

        foreach (var v in values)
        {
            reset.Fit(v);
        }

        RunningStatistics.Cauchy fresh = new(20);
        foreach (var v in values)
        {
            fresh.Fit(v);
        }

        Assert.Equal(1000, reset.Nobs);
        Assert.Equal(1000, fresh.Nobs);
        Assert.Equal(fresh.Location, reset.Location);
        Assert.Equal(fresh.Scale, reset.Scale);
        foreach (var p in new[] { 0.25, 0.5, 0.75 })
        {
            Assert.Equal(fresh.Quantile(p), reset.Quantile(p));
        }

        foreach (var x in new[] { 0.25, 0.5, 0.75 })
        {
            Assert.Equal(fresh.Cdf(x), reset.Cdf(x));
        }
    }

    // The base Clone is CloneEmpty followed by Merge(self), and merging into an
    // empty receiver is bitwise exact on the carried empirical CDF, so the copy
    // must carry the source's readouts bit for bit. The bin count has to travel
    // with CloneEmpty: merging a 37-bin source into a default-bin clone would
    // otherwise throw, so a successful merge also proves the configuration was
    // carried.
    [Fact]
    public void Gate_CauchyCloneMatchesSourceBitwise()
    {
        RunningStatistics.Cauchy stat = new(37);
        foreach (var v in CauchySample(111, -5.0, 2.0, 20261304L))
        {
            stat.Fit(v);
        }

        Assert.Equal(111, stat.Nobs);

        var clone = stat.Clone();
        Assert.Equal(111, clone.Nobs);
        Assert.Equal(stat.Location, clone.Location);
        Assert.Equal(stat.Scale, clone.Scale);
        foreach (var p in new[] { 0.05, 0.25, 0.5, 0.75, 0.95 })
        {
            Assert.Equal(stat.Quantile(p), clone.Quantile(p));
        }

        foreach (var x in new[] { -10.0, -5.0, 0.0 })
        {
            Assert.Equal(stat.Cdf(x), clone.Cdf(x));
        }

        var emptied = stat.CloneEmpty();
        Assert.Equal(0, emptied.Nobs);
        Assert.Equal(37, emptied.NumBins);
        emptied.Merge(stat);
        Assert.Equal(111, emptied.Nobs);
        Assert.Equal(stat.Location, emptied.Location);
        Assert.Equal(stat.Scale, emptied.Scale);
    }

    // Degenerate constant data at exactly one full flush: the window is the
    // constant repeated, so the location reads the constant exactly and the
    // half interquartile range reads zero exactly. With zero scale the fitted
    // distribution is a point, and the surface reads the point the documented
    // way: quantiles answer the location, Cdf answers the step 0/1 either side
    // of it, and at the point itself and in the density the zero scale gives
    // NaN, the same shape Normal's surface reads at zero standard deviation.
    [Fact]
    public void Gate_CauchyConstantStreamDegenerateReadouts()
    {
        RunningStatistics.Cauchy stat = new(4);
        for (var i = 0; i < 4; i++)
        {
            stat.Fit(7.0);
        }

        Utils.AssertIsApproximate(7.0, stat.Location, 0);
        Utils.AssertIsApproximate(0.0, stat.Scale, 0);
        Utils.AssertIsApproximate(7.0, stat.Quantile(0.5), 0);
        Utils.AssertIsApproximate(7.0, stat.Quantile(0.25), 0);
        Utils.AssertIsApproximate(7.0, stat.Quantile(0.9), 0);

        Assert.Equal(0.0, stat.Cdf(6.99));
        Assert.Equal(1.0, stat.Cdf(7.01));
        Assert.True(double.IsNaN(stat.Cdf(7.0)), "at the point of the degenerate fit the Cdf reads NaN");
        Assert.True(double.IsNaN(stat.Pdf(7.0)), "the degenerate density reads NaN everywhere");
        Assert.True(double.IsNaN(stat.Pdf(7.01)), "the degenerate density reads NaN everywhere");
    }

    // Extreme magnitudes. The estimator reads quantiles and differences of
    // quantiles; it never squares an observation. Two shapes matter: a stream
    // displaced to 1e100, where a moments-based estimator's squares would have
    // no room to represent the spread, and a stream whose scale is 1e154, where
    // any squared quantity would overflow to infinity outright. The fitted
    // readouts must stay finite and match the two-pass sorted-sample reference.
    [Fact]
    public void Gate_CauchyExtremeMagnitudeNoOverflow()
    {
        var shapes = new[] { (1e100, 1e97, 20261305L), (-1e100, 1e97, 20261306L), (0.0, 1e154, 20261307L) };
        foreach (var (x0, scale, seed) in shapes)
        {
            var xs = CauchySample(50_000, x0, scale, seed);
            RunningStatistics.Cauchy stat = new(50);
            for (var i = 0; i < xs.Count; i++)
            {
                stat.Fit(xs[i]);
            }

            Assert.True(!(double.IsNaN(stat.Location) || double.IsInfinity(stat.Location)),
                        $"the location overflowed at (x0, scale) ({x0}, {scale})");
            Assert.True(!(double.IsNaN(stat.Scale) || double.IsInfinity(stat.Scale)),
                        $"the scale overflowed at (x0, scale) ({x0}, {scale})");
            Assert.True(stat.Scale > 0, $"a Cauchy stream's scale estimate must stay positive at (x0, scale) ({x0}, {scale})");

            var refLocation = SortedQuantile(xs, 0.5);
            var refScale = 0.5 * (SortedQuantile(xs, 0.75) - SortedQuantile(xs, 0.25));
            Assert.True(PropertyHelpers.WithinAbsolute(refLocation, stat.Location, 0.1 * scale),
                        PropertyHelpers.Describe($"Location vs the sample's median at (x0, scale) ({x0}, {scale})", refLocation, stat.Location));
            Assert.True(PropertyHelpers.WithinAbsolute(refScale, stat.Scale, 0.1 * scale),
                        PropertyHelpers.Describe($"Scale vs the sample's half interquartile range at (x0, scale) ({x0}, {scale})", refScale, stat.Scale));
            var interior = stat.Quantile(0.95);
            Assert.True(!(double.IsNaN(interior) || double.IsInfinity(interior)),
                        "an interior quantile of the surface must stay finite");

            // The median of the fitted distribution is its location: the Cdf at
            // the fitted location must read one half.
            Assert.True(PropertyHelpers.WithinAbsolute(0.5, stat.Cdf(stat.Location), 0.05),
                        PropertyHelpers.Describe($"Cdf at the fitted location at (x0, scale) ({x0}, {scale})", 0.5, stat.Cdf(stat.Location)));
        }
    }
}
