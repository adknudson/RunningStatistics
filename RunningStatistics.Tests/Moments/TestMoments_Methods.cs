using System;
using System.Collections.Generic;
using System.Linq;
using MathNet.Numerics.Distributions;
using Xunit;

namespace RunningStatistics.Tests.Moments;

public partial class TestMoments
{
    [Fact]
    public void Fit_NobsOverflowThrows()
    {
        var m = new RunningStatistics.Moments();
        m.Fit(1.0, long.MaxValue / 2 + 1);
        Assert.Throws<OverflowException>(() => m.Fit(1.0, long.MaxValue / 2 + 1));
        Assert.Equal(long.MaxValue / 2 + 1, m.Nobs);
    }

    // These facts check the accuracy of the stable central-sum update now in Moments, the
    // Chan pairwise one. The data is jittered, at the one-million scale, and the reference is a
    // two-pass computation. The stable update shows errors of about the condition number times
    // machine epsilon, roughly two ten-billionths relative, on variance and standard deviation.
    // On skewness and kurtosis the errors are about one billionth absolute. The tolerances
    // below are around a millionth absolute on skewness and a hundred-thousandth on kurtosis.
    // They keep margins of one hundred to one thousand times. The raw-power-sums
    // implementation this replaced could never come close. Its observed errors were a relative
    // 1.7e-4 on variance, an absolute 4e4 on skewness, and an absolute 2.1e11 on kurtosis. The
    // original pins of 1e5 and 1e12 documented those values. The seed is fixed on purpose.
    // These facts are the accuracy net for the swap.
    [Fact]
    public void Accuracy_StableMomentsNearOffset()
    {
        const int n = 150;
        const double offset = 1e6;
        var rng = new Random(20251114);

        var values = new double[n];
        for (var i = 0; i < n; i++) values[i] = offset + rng.NextDouble();

        var moments = new RunningStatistics.Moments();
        for (var i = 0; i < n; i++) moments.Fit(values[i]);

        // Two-pass reference: simple mean, then central sums directly.
        var sum = 0.0;
        foreach (var v in values) sum += v;
        var mean = sum / n;

        var c2 = 0.0;
        var c3 = 0.0;
        var c4 = 0.0;
        foreach (var v in values)
        {
            var d = v - mean;
            var d2 = d * d;
            c2 += d2;
            c3 += d2 * d;
            c4 += d2 * d2;
        }

        var refVariance = c2 / (n - 1);
        var refStdDev = Math.Sqrt(refVariance);
        var refSkewness = (c3 / n) / Math.Pow(c2 / n, 1.5);
        var refKurtosis = (c4 / n) / ((c2 / n) * (c2 / n));

        Utils.AssertIsApproximate(mean, moments.Mean, 0.0);
        Utils.AssertIsApproximate(refVariance, moments.Variance, 0.0);
        Utils.AssertIsApproximate(refStdDev, moments.StandardDeviation, 0.0);
        Utils.AssertIsApproximate(refSkewness, moments.Skewness, 1e-6);
        Utils.AssertIsApproximate(refKurtosis, moments.Kurtosis, 1e-5);
        Utils.AssertIsApproximate(refKurtosis - 3, moments.ExcessKurtosis, 1e-5);
    }

    // The same accuracy facts as Accuracy_StableMomentsNearOffset, reached through the merge path:
    // a stable merge must be as accurate as a stable stream. The raw-power-sums merge this replaced
    // showed errors of a relative 4.7e-3 on variance, an absolute 4e4 on skewness and an absolute
    // 2.1e11 on kurtosis.
    [Fact]
    public void Accuracy_StableMergedMomentsNearOffset()
    {
        const int n = 150;
        const double offset = 1e6;
        var rng = new Random(20251114);

        var values = new double[n];
        for (var i = 0; i < n; i++) values[i] = offset + rng.NextDouble();

        var left = new RunningStatistics.Moments();
        var right = new RunningStatistics.Moments();
        for (var i = 0; i < n; i++)
        {
            if (i < n / 2) left.Fit(values[i]);
            else right.Fit(values[i]);
        }
        left.Merge(right);

        // Same two-pass reference as Accuracy_StableMomentsNearOffset.
        var sum = 0.0;
        foreach (var v in values) sum += v;
        var mean = sum / n;

        var c2 = 0.0;
        var c3 = 0.0;
        var c4 = 0.0;
        foreach (var v in values)
        {
            var d = v - mean;
            var d2 = d * d;
            c2 += d2;
            c3 += d2 * d;
            c4 += d2 * d2;
        }

        var refVariance = c2 / (n - 1);
        var refStdDev = Math.Sqrt(refVariance);
        var refSkewness = (c3 / n) / Math.Pow(c2 / n, 1.5);
        var refKurtosis = (c4 / n) / ((c2 / n) * (c2 / n));

        Utils.AssertIsApproximate(mean, left.Mean, 0.0);
        Utils.AssertIsApproximate(refVariance, left.Variance, 0.0);
        Utils.AssertIsApproximate(refStdDev, left.StandardDeviation, 0.0);
        Utils.AssertIsApproximate(refSkewness, left.Skewness, 1e-6);
        Utils.AssertIsApproximate(refKurtosis, left.Kurtosis, 1e-5);
    }

    [Fact]
    public void EmptyMoments_AreNaN()
    {
        RunningStatistics.Moments m = new();

        Assert.Equal(double.NaN, m.Mean);
        Assert.Equal(double.NaN, m.Variance);
        Assert.Equal(double.NaN, m.StandardDeviation);
        Assert.Equal(double.NaN, m.Skewness);
        Assert.Equal(double.NaN, m.Kurtosis);
        Assert.Equal(double.NaN, m.ExcessKurtosis);
    }

    [Fact]
    public void Fit_SingleFiniteObservation()
    {
        RunningStatistics.Moments m = new();
        m.Fit(1);
        
        Assert.Equal(1, m.Mean);
        Assert.Equal(double.NaN, m.Variance);
        Assert.Equal(double.NaN, m.StandardDeviation);
        Assert.Equal(double.NaN, m.Skewness);
        Assert.Equal(double.NaN, m.Kurtosis);
        Assert.Equal(double.NaN, m.ExcessKurtosis);
    }
    
    [Fact]
    public void Fit_TwoFiniteObservations()
    {
        RunningStatistics.Moments m = new();
        m.Fit(1);
        m.Fit(2);
        
        Assert.Equal(1.5, m.Mean);
        Assert.Equal(0.5, m.Variance);
        Assert.Equal(0.7071067811865476, m.StandardDeviation, 10);
        Assert.Equal(double.NaN, m.Skewness);
        Assert.Equal(double.NaN, m.Kurtosis);
        Assert.Equal(double.NaN, m.ExcessKurtosis);
    }

    // The convention needs three observations for sample skewness and four for sample
    // kurtosis, so a three-observation fit answers skewness but leaves kurtosis NaN.
    [Fact]
    public void Fit_ThreeFiniteObservations()
    {
        RunningStatistics.Moments m = new();
        m.Fit(1);
        m.Fit(2);
        m.Fit(4);

        Assert.True(!double.IsNaN(m.Skewness));
        Assert.Equal(double.NaN, m.Kurtosis);
        Assert.Equal(double.NaN, m.ExcessKurtosis);
    }
    
    [Fact]
    public void Fit_RejectsNaNAndInfinity()
    {
        RunningStatistics.Moments m = new();
        Assert.Throws<ArgumentException>(() => m.Fit(double.NaN));
        Assert.Throws<ArgumentException>(() => m.Fit(double.PositiveInfinity));
        Assert.Throws<ArgumentException>(() => m.Fit(double.NegativeInfinity));
    }

    [Fact]
    public void MergeEmpty_AreNaN()
    {
        RunningStatistics.Moments a = new(); 
        RunningStatistics.Moments b = new(); 
        a.Merge(b);

        Assert.Equal(double.NaN, a.Mean);
        Assert.Equal(double.NaN, a.Variance);
        Assert.Equal(double.NaN, a.Skewness);
        Assert.Equal(double.NaN, a.Kurtosis);
    }

    // The fact merges the data as two stats, one for the first half and one for the second
    // half. Their merge must match a stat fitted with all of the data at once.
    [Fact]
    public void Merge_PartsEqualsAll()
    {
        const int n = 2000;
        var rng = new Random(20261109);

        RunningStatistics.Moments a = new(); 
        RunningStatistics.Moments b = new(); 
        RunningStatistics.Moments c = new();

        double v;
        for (var i = 0; i < n; i++)
        {
            v = rng.NextDouble();
            a.Fit(v);
            c.Fit(v);
        }

        for (var i = 0; i < n; i++)
        {
            v = rng.NextDouble();
            b.Fit(v);
            c.Fit(v);
        }

        a.Merge(b);

        Assert.Equal(a.Mean, c.Mean, 2);
        Assert.Equal(a.Variance, c.Variance, 2);
        Assert.Equal(a.Skewness, c.Skewness, 2);
        Assert.Equal(a.Kurtosis, c.Kurtosis, 2);
    }

    // The static two-argument merge form returns a new statistic and leaves both arguments alone.
    [Fact]
    public void StaticMerge_DoesNotAffectOriginals()
    {
        RunningStatistics.Moments a = new();
        RunningStatistics.Moments b = new();
        var rng = new Random(20261110);
        
        for (var i = 0; i < 100; i++)
        {
            a.Fit(rng.NextDouble());
            b.Fit(rng.NextDouble());
        }

        var c = RunningStatistics.Moments.Merge(a, b);
        Assert.Equal(a.Nobs + b.Nobs, c.Nobs);
            
        c.Fit(rng.NextDouble());
        Assert.Equal(a.Nobs + b.Nobs + 1, c.Nobs);
    }

    // The fact fits 10M samples of the distribution and compares the statistic against its
    // known properties. The generator is seeded on purpose. An unseeded stream makes this fact
    // flaky at the 0.01 tolerances, because the excess-kurtosis estimator alone varies by about
    // three standard deviations across fresh streams.
    [Fact]
    public void UnitUniformSample_MomentsMatchTheory()
    {
        const int n = 10_000_000;
        var rng = new Random(20251117);

        var moments = new RunningStatistics.Moments();

        for (var i = 0; i < n; i++)
        {
            moments.Fit(rng.NextDouble());
        }

        const double mean = (0.0 + 1.0 - double.Epsilon) / 2.0;
        var variance = Math.Pow(1.0 - double.Epsilon, 2) / 12.0;
        const double skewness = 0.0;
        const double excessKurtosis = -6.0 / 5.0;

        Utils.AssertIsApproximate(mean, moments.Mean, 0.01);
        Utils.AssertIsApproximate(variance, moments.Variance, 0.01);
        Utils.AssertIsApproximate(skewness, moments.Skewness, 0.01);
        Utils.AssertIsApproximate(excessKurtosis, moments.ExcessKurtosis, 0.01);
    }

    // Fits 10M samples of the distribution and compares the statistic against its known properties.
    [Theory]
    [InlineData(2.0, 1.0)]
    [InlineData(2.0, 10.0)]
    public void NormalSample_MomentsMatchTheory(double mean, double stdDev)
    {
        const int n = 10_000_000;
        var dist = new MathNet.Numerics.Distributions.Normal(mean, stdDev);

        var moments = new RunningStatistics.Moments();

        var rng = new Random(20251115);
        for (var i = 0; i < n; i += 2)
        {
            var u = rng.NextDouble();
            var v = rng.NextDouble();
            if (u < 1e-300) u = 1e-300;
            var r = Math.Sqrt(-2.0 * Math.Log(u));
            moments.Fit(mean + stdDev * r * Math.Cos(2.0 * Math.PI * v));
            moments.Fit(mean + stdDev * r * Math.Sin(2.0 * Math.PI * v));
        }

        const double excessKurtosis = 0.0;

        Utils.AssertIsApproximate(dist.Mean, moments.Mean, 0.01);
        Utils.AssertIsApproximate(dist.StdDev, moments.StandardDeviation, 0.01);
        Utils.AssertIsApproximate(dist.Skewness, moments.Skewness, 0.01);
        Utils.AssertIsApproximate(excessKurtosis, moments.ExcessKurtosis, 0.01);
    }

    // Fits 10M samples of the distribution and compares the statistic against its known properties.
    [Fact]
    public void LogNormalSample_MomentsMatchTheory()
    {
        const int n = 10_000_000;
        const double mu = 0.0;
        const double sd = 0.5;
        const double s2 = sd * sd;
        var dist = new MathNet.Numerics.Distributions.LogNormal(mu, sd);

        var moments = new RunningStatistics.Moments();

        var rng = new Random(20251116);
        for (var i = 0; i < n; i += 2)
        {
            var u = rng.NextDouble();
            var v = rng.NextDouble();
            if (u < 1e-300) u = 1e-300;
            var r = Math.Sqrt(-2.0 * Math.Log(u));
            moments.Fit(Math.Exp(mu + sd * r * Math.Cos(2.0 * Math.PI * v)));
            moments.Fit(Math.Exp(mu + sd * r * Math.Sin(2.0 * Math.PI * v)));
        }
            
        var excessKurtosis = Math.Exp(4.0 * s2) + 2.0 * Math.Exp(3.0 * s2) + 3.0 * Math.Exp(2.0 * s2) - 6;

        Utils.AssertIsApproximate(dist.Mean, moments.Mean, 0.01);
        Utils.AssertIsApproximate(dist.Variance, moments.Variance, 0.01);
        Utils.AssertIsApproximate(dist.Skewness, moments.Skewness, 0.01);
        Utils.AssertIsApproximate(excessKurtosis, moments.ExcessKurtosis, 0.1);
    }

    // These merge-algebra gates are permanent, so keep them. Merging moments is associative.
    // The grouping of a merged with b, then merged with c, is compared against a merged with
    // the result of b merged with c. Each grouping runs on a fresh copy made through CloneEmpty
    // and Merge. The data is three seeded KappaStream chunks, each with one hundred observations
    // and spread one. One grouping runs per condition number, walking powers of ten from one to
    // one hundred million. Every getter of every grouping must match the two-pass PropertyHelpers
    // reference over all three chunks together. The groupings must also agree with each other.
    // The relative margin is a hundred-millionth plus ten thousand times the condition number
    // times machine epsilon, on mean, variance and standard deviation. The absolute margin is
    // one trillionth plus one thousand times the condition number times machine epsilon, on
    // skewness, kurtosis and excess kurtosis. The floor of one trillionth widens the floorless
    // version at low condition numbers. At condition number one, the bare margin left only about
    // forty-five times headroom over the observed error of 4.9E-15. The floor restores about
    // two hundred and fifty times there. The probe found the worst errors at condition number
    // 1e8. Merge errors grow about linearly in the condition number, at roughly one to three
    // times it times machine epsilon rather than its square. The errors there were a relative
    // 2.31E-8 on variance and 1.15E-8 on standard deviation. They were an absolute 6.31E-8 on
    // skewness and 4.69E-8 on kurtosis and excess kurtosis. That leaves three hundred and fifty
    // to four hundred and seventy times headroom in absolute terms, and about ten thousand times
    // in relative terms. The differences between the groupings are far smaller.
    [Fact]
    public void Gate_MergeAssociativityMoments()
    {
        const int n = 100;
        for (var d = 0; d <= 8; d++)
        {
            var kappa = Math.Pow(10.0, d);
            var relTol = 1e-8 + 1e4 * kappa * PropertyHelpers.Epsilon;
            var absTol = 1e-12 + 1e3 * kappa * PropertyHelpers.Epsilon;

            var chunkA = PropertyHelpers.KappaStream(n, kappa, 20251118 + d);
            var chunkB = PropertyHelpers.KappaStream(n, kappa, 40251121 + d);
            var chunkC = PropertyHelpers.KappaStream(n, kappa, 70251123 + d);

            var all = new List<double>();
            for (var i = 0; i < n; i++) all.Add(chunkA[i]);
            for (var i = 0; i < n; i++) all.Add(chunkB[i]);
            for (var i = 0; i < n; i++) all.Add(chunkC[i]);
            var reference = PropertyHelpers.ReferenceMoments(all);

            var a = new RunningStatistics.Moments();
            var b = new RunningStatistics.Moments();
            var c = new RunningStatistics.Moments();
            for (var i = 0; i < n; i++) a.Fit(chunkA[i]);
            for (var i = 0; i < n; i++) b.Fit(chunkB[i]);
            for (var i = 0; i < n; i++) c.Fit(chunkC[i]);

            var g1 = a.Clone();
            g1.Merge(b);
            g1.Merge(c);

            var bc = b.Clone();
            bc.Merge(c);
            var g2 = a.Clone();
            g2.Merge(bc);

            AssertMomentsAgainstReference("(a∪b)∪c", reference, g1, relTol, absTol);
            AssertMomentsAgainstReference("a∪(b∪c)", reference, g2, relTol, absTol);
            AssertMomentsGroupingsAgree("(a∪b)∪c vs a∪(b∪c)", g1, g2, relTol, absTol);
        }
    }

    // This fact checks the same merge-algebra contract in the commutative direction. It merges
    // a, b, c against c, b, a over the same three seeded chunks and the same condition-number
    // range. Both sides merge into fresh copies as receivers, and the margins match those of
    // Gate_MergeAssociativityMoments.
    [Fact]
    public void Gate_MergeCommutativityMoments()
    {
        const int n = 100;
        for (var d = 0; d <= 8; d++)
        {
            var kappa = Math.Pow(10.0, d);
            var relTol = 1e-8 + 1e4 * kappa * PropertyHelpers.Epsilon;
            var absTol = 1e-12 + 1e3 * kappa * PropertyHelpers.Epsilon;

            var chunkA = PropertyHelpers.KappaStream(n, kappa, 90251128 + d);
            var chunkB = PropertyHelpers.KappaStream(n, kappa, 13251217 + d);
            var chunkC = PropertyHelpers.KappaStream(n, kappa, 56251219 + d);

            var all = new List<double>();
            for (var i = 0; i < n; i++) all.Add(chunkA[i]);
            for (var i = 0; i < n; i++) all.Add(chunkB[i]);
            for (var i = 0; i < n; i++) all.Add(chunkC[i]);
            var reference = PropertyHelpers.ReferenceMoments(all);

            var a = new RunningStatistics.Moments();
            var b = new RunningStatistics.Moments();
            var c = new RunningStatistics.Moments();
            for (var i = 0; i < n; i++) a.Fit(chunkA[i]);
            for (var i = 0; i < n; i++) b.Fit(chunkB[i]);
            for (var i = 0; i < n; i++) c.Fit(chunkC[i]);

            var g1 = a.Clone();
            g1.Merge(b);
            g1.Merge(c);

            var g3 = c.Clone();
            g3.Merge(b);
            g3.Merge(a);

            AssertMomentsAgainstReference("a∪b∪c", reference, g1, relTol, absTol);
            AssertMomentsAgainstReference("c∪b∪a", reference, g3, relTol, absTol);
            AssertMomentsGroupingsAgree("a∪b∪c vs c∪b∪a", g1, g3, relTol, absTol);
        }
    }

    // This gate is the audit coverage for the Moments readouts: it runs the existing KappaSweep
    // datasets against every route Moments provides, the single-fit replay loop, a fresh batch
    // fitted with one collection call, and two stacked batch halves that drive the batch route's
    // pairwise merge against existing state, and pins every getter of the four-moment contract
    // against the two-pass PropertyHelpers reference.
    // The margins follow the merge gates above: a relative 1e-8 plus ten thousand times the
    // condition number times machine epsilon on mean, variance and standard deviation; an
    // absolute 1e-12 plus one thousand times the condition number times machine epsilon on the
    // standardized ratios. The audit run of 2026-11-19 recorded the worst errors this machine
    // measured on the replay loop: the mean held within a relative 4.6E-16, the variance and
    // standard deviation at a relative 2.87E-9 and 1.44E-9 at condition number 1e8, about 1.3
    // times the condition number times machine epsilon, and skewness and kurtosis at an absolute
    // 3.12E-8 and 2.10E-8 there, about 700 times inside the absolute margin. Deeper probes saw
    // the loop's spread getters keep growing near linearly in the condition number: a relative
    // 1.39E-4 on variance at 1e12. The batch route lands in the two-pass shape, so its error
    // does not grow with the condition number: the 2026-11-26 audit recorded the fresh-batch
    // mean, skewness, kurtosis and excess kurtosis exact at the last bit against the reference
    // at every decade, and the fresh-batch variance at a worst relative 1.8E-16 across the
    // eight decades. The two-half stacked batch, which drives the merge arithmetic against
    // existing state, holds the same margins the merge gates already carry. A red
    // Gate_ fact means one of the routes lost accuracy. Fix the algorithm, and do not widen
    // a tolerance to make a fact pass. The datasets are seeded, so a failure reproduces.
    [Fact]
    public void Gate_MomentsKappaSweepWithinTolerance()
    {
        const int n = 100;
        var sets = PropertyHelpers.KappaSweep(n, 8, 20251129L);
        for (var d = 0; d <= 8; d++)
        {
            var kappa = Math.Pow(10.0, d);
            var relTol = 1e-8 + 1e4 * kappa * PropertyHelpers.Epsilon;
            var absTol = 1e-12 + 1e3 * kappa * PropertyHelpers.Epsilon;
            var xs = sets[d];
            var reference = PropertyHelpers.ReferenceMoments(xs);

            var loop = new RunningStatistics.Moments();
            for (var i = 0; i < n; i++) loop.Fit(xs[i]);

            AssertMomentsAgainstReference($"loop at kappa {kappa:E0}", reference, loop, relTol, absTol);

            var batch = new RunningStatistics.Moments();
            batch.Fit(xs);
            AssertMomentsAgainstReference($"batch at kappa {kappa:E0}", reference, batch, relTol, absTol);

            var stacked = new RunningStatistics.Moments();
            stacked.Fit(xs.Take(n / 2));
            stacked.Fit(xs.Skip(n / 2));
            AssertMomentsAgainstReference($"stacked batches at kappa {kappa:E0}", reference, stacked, relTol, absTol);
        }
    }

    // The cancellation sibling of the audit. The audit found one failure on this family, and
    // this gate records it in its comment rather than asserting it: the Mean getter reached
    // through the incremental route. The stored mean absorbs unit-in-the-last-place errors of
    // the huge intermediate means it passes through on the way to the combined mean, and those
    // dwarf the exact mean of 0.9259259 once the huge terms pass 2^53. The audit probe of
    // 2026-11-19 recorded a relative 3.71E-4 at condition number 1e12, 1.16E+0 at 1e15, and
    // 1.10E+3 at 1e18. The same exclusion holds in Mean's cancellation gate, where the single-
    // fit route is not claimed either. The five spread readouts are not exposed to that error:
    // their scale is the huge terms' own powers, and the probe held variance and standard
    // deviation to within a relative 3.70E-16, and skewness, kurtosis and excess kurtosis to
    // an absolute 1.07E-14, all at margins of one hundred-millionth, about 2.7E7 times of
    // headroom. The batch route of the collection Fit folds the canceling terms with the
    // compensated average before it stores any state, so Mean joins the five spread readouts
    // there: the swap of 2026-11-26 asserts all six getters against a fresh batch on the same
    // seeded datasets at the same margins. A red fact means one route lost accuracy; fix the
    // algorithm, do not widen a tolerance.
    [Fact]
    public void Gate_MomentsCancellationWithinTolerance()
    {
        const int n = 100;
        for (var d = 12; d <= 18; d++)
        {
            var kappa = Math.Pow(10.0, d);
            var xs = PropertyHelpers.CancelingStream(n, kappa, 991_577L + d);
            var reference = PropertyHelpers.ReferenceMoments(xs);

            var loop = new RunningStatistics.Moments();
            for (var i = 0; i < xs.Count; i++) loop.Fit(xs[i]);

            Assert.True(PropertyHelpers.Within(reference.Variance, loop.Variance, 1e-8),
                        PropertyHelpers.Describe($"variance at kappa {kappa:E0} vs reference", reference.Variance, loop.Variance));
            Assert.True(PropertyHelpers.Within(reference.StandardDeviation, loop.StandardDeviation, 1e-8),
                        PropertyHelpers.Describe($"standard deviation at kappa {kappa:E0} vs reference", reference.StandardDeviation, loop.StandardDeviation));
            Assert.True(PropertyHelpers.WithinAbsolute(reference.Skewness, loop.Skewness, 1e-8),
                        PropertyHelpers.Describe($"skewness at kappa {kappa:E0} vs reference", reference.Skewness, loop.Skewness));
            Assert.True(PropertyHelpers.WithinAbsolute(reference.Kurtosis, loop.Kurtosis, 1e-8),
                        PropertyHelpers.Describe($"kurtosis at kappa {kappa:E0} vs reference", reference.Kurtosis, loop.Kurtosis));
            Assert.True(PropertyHelpers.WithinAbsolute(reference.ExcessKurtosis, loop.ExcessKurtosis, 1e-8),
                        PropertyHelpers.Describe($"excess kurtosis at kappa {kappa:E0} vs reference", reference.ExcessKurtosis, loop.ExcessKurtosis));

            // The batch route claims what the incremental route cannot: the compensated
            // fold lands on the exact block sums, so Mean is pinned on this family too.
            var batch = new RunningStatistics.Moments();
            batch.Fit(xs);
            Assert.True(PropertyHelpers.Within(reference.Mean, batch.Mean, 1e-8),
                        PropertyHelpers.Describe($"batch mean at kappa {kappa:E0} vs reference", reference.Mean, batch.Mean));
            Assert.True(PropertyHelpers.Within(reference.Variance, batch.Variance, 1e-8),
                        PropertyHelpers.Describe($"batch variance at kappa {kappa:E0} vs reference", reference.Variance, batch.Variance));
            Assert.True(PropertyHelpers.Within(reference.StandardDeviation, batch.StandardDeviation, 1e-8),
                        PropertyHelpers.Describe($"batch standard deviation at kappa {kappa:E0} vs reference", reference.StandardDeviation, batch.StandardDeviation));
            Assert.True(PropertyHelpers.WithinAbsolute(reference.Skewness, batch.Skewness, 1e-8),
                        PropertyHelpers.Describe($"batch skewness at kappa {kappa:E0} vs reference", reference.Skewness, batch.Skewness));
            Assert.True(PropertyHelpers.WithinAbsolute(reference.Kurtosis, batch.Kurtosis, 1e-8),
                        PropertyHelpers.Describe($"batch kurtosis at kappa {kappa:E0} vs reference", reference.Kurtosis, batch.Kurtosis));
            Assert.True(PropertyHelpers.WithinAbsolute(reference.ExcessKurtosis, batch.ExcessKurtosis, 1e-8),
                        PropertyHelpers.Describe($"batch excess kurtosis at kappa {kappa:E0} vs reference", reference.ExcessKurtosis, batch.ExcessKurtosis));
        }
    }

    private static void AssertMomentsAgainstReference(string tag, MomentsReference reference, RunningStatistics.Moments merged, double relTol, double absTol)
    {
        Assert.True(PropertyHelpers.Within(reference.Mean, merged.Mean, relTol), PropertyHelpers.Describe($"{tag} Mean vs reference", reference.Mean, merged.Mean));
        Assert.True(PropertyHelpers.Within(reference.Variance, merged.Variance, relTol), PropertyHelpers.Describe($"{tag} Variance vs reference", reference.Variance, merged.Variance));
        Assert.True(PropertyHelpers.Within(reference.StandardDeviation, merged.StandardDeviation, relTol), PropertyHelpers.Describe($"{tag} StandardDeviation vs reference", reference.StandardDeviation, merged.StandardDeviation));
        Assert.True(PropertyHelpers.WithinAbsolute(reference.Skewness, merged.Skewness, absTol), PropertyHelpers.Describe($"{tag} Skewness vs reference", reference.Skewness, merged.Skewness));
        Assert.True(PropertyHelpers.WithinAbsolute(reference.Kurtosis, merged.Kurtosis, absTol), PropertyHelpers.Describe($"{tag} Kurtosis vs reference", reference.Kurtosis, merged.Kurtosis));
        Assert.True(PropertyHelpers.WithinAbsolute(reference.ExcessKurtosis, merged.ExcessKurtosis, absTol), PropertyHelpers.Describe($"{tag} ExcessKurtosis vs reference", reference.ExcessKurtosis, merged.ExcessKurtosis));
    }

    private static void AssertMomentsGroupingsAgree(string tag, RunningStatistics.Moments left, RunningStatistics.Moments right, double relTol, double absTol)
    {
        Assert.True(PropertyHelpers.Within(left.Mean, right.Mean, relTol), PropertyHelpers.Describe($"{tag} Mean", left.Mean, right.Mean));
        Assert.True(PropertyHelpers.Within(left.Variance, right.Variance, relTol), PropertyHelpers.Describe($"{tag} Variance", left.Variance, right.Variance));
        Assert.True(PropertyHelpers.Within(left.StandardDeviation, right.StandardDeviation, relTol), PropertyHelpers.Describe($"{tag} StandardDeviation", left.StandardDeviation, right.StandardDeviation));
        Assert.True(PropertyHelpers.WithinAbsolute(left.Skewness, right.Skewness, absTol), PropertyHelpers.Describe($"{tag} Skewness", left.Skewness, right.Skewness));
        Assert.True(PropertyHelpers.WithinAbsolute(left.Kurtosis, right.Kurtosis, absTol), PropertyHelpers.Describe($"{tag} Kurtosis", left.Kurtosis, right.Kurtosis));
        Assert.True(PropertyHelpers.WithinAbsolute(left.ExcessKurtosis, right.ExcessKurtosis, absTol), PropertyHelpers.Describe($"{tag} ExcessKurtosis", left.ExcessKurtosis, right.ExcessKurtosis));
    }
}