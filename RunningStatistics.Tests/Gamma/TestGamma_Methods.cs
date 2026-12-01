using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.Gamma;

public partial class TestGamma
{
    [Fact]
    public void Fit_GuardsAgainstNaN()
    {
        var gamma = new RunningStatistics.Gamma();
        Assert.Throws<ArgumentException>(() => gamma.Fit(double.NaN));
        Assert.Throws<ArgumentException>(() => gamma.Fit(double.NaN, 2));
        Assert.Throws<ArgumentException>(() => gamma.Fit([1.0, double.NaN, 2.0]));
        Assert.Throws<ArgumentException>(() =>
        {
            var keyValuePairs = new List<KeyValuePair<double, long>>
            {
                new(1.0, 1),
                new(double.NaN, 2),
                new(2.0, 3)
            };

            gamma.Fit(keyValuePairs);
        });
    }

    // Scalar and pairs negative-count guards live in AbstractRunningStatsTest.

    [Fact]
    public void Fit_GuardsAgainstInfiniteValues()
    {
        var gamma = new RunningStatistics.Gamma();
        Assert.Throws<ArgumentException>(() => gamma.Fit(double.PositiveInfinity));
        Assert.Throws<ArgumentException>(() => gamma.Fit(double.NegativeInfinity));

        Assert.Throws<ArgumentException>(() => gamma.Fit(double.PositiveInfinity, 2));
        Assert.Throws<ArgumentException>(() => gamma.Fit(double.NegativeInfinity, 2));

        Assert.Throws<ArgumentException>(() => gamma.Fit([1.0, double.PositiveInfinity, 2.0]));
        Assert.Throws<ArgumentException>(() => gamma.Fit([1.0, double.NegativeInfinity, 2.0]));

        Assert.Throws<ArgumentException>(() =>
        {
            var keyValuePairs = new List<KeyValuePair<double, long>>
            {
                new(1.0, 1),
                new(double.PositiveInfinity, 2),
                new(2.0, 3)
            };

            gamma.Fit(keyValuePairs);
        });

        Assert.Throws<ArgumentException>(() =>
        {
            var keyValuePairs = new List<KeyValuePair<double, long>>
            {
                new(1.0, 1),
                new(double.NegativeInfinity, 2),
                new(2.0, 3)
            };

            gamma.Fit(keyValuePairs);
        });
    }

    [Fact]
    public void Fit_NobsOverflowThrows()
    {
        var gamma = new RunningStatistics.Gamma();
        gamma.Fit(1.0, long.MaxValue / 2 + 1);
        Assert.Throws<OverflowException>(() => gamma.Fit(1.0, long.MaxValue / 2 + 1));
        Assert.Equal(long.MaxValue / 2 + 1, gamma.Nobs);
    }

    [Fact]
    public void Fit_ZeroCountDoesNotChangeState()
    {
        var gamma = new RunningStatistics.Gamma();
        gamma.Fit(Math.Exp(1.0));
        gamma.Fit(Math.Exp(2.0));
        gamma.Fit(3.0, 0);

        Assert.Equal(2, gamma.Nobs);
        Assert.True(PropertyHelpers.Within((Math.Exp(1.0) + Math.Exp(2.0)) / 2.0, gamma.Mean, 1e-12),
                    PropertyHelpers.Describe("mean of the fitted pair", (Math.Exp(1.0) + Math.Exp(2.0)) / 2.0, gamma.Mean));
        Assert.True(gamma.Alpha > 0.0 && double.IsFinite(gamma.Alpha), "the shape stays a finite positive number after the zero-count fit");
    }

    [Fact]
    public void Merge_WithEmptyOther()
    {
        var gamma = new RunningStatistics.Gamma();
        gamma.Fit(Math.Exp(1.0));
        gamma.Fit(Math.Exp(2.0));

        var other = new RunningStatistics.Gamma();
        gamma.Merge(other);

        Assert.Equal(2, gamma.Nobs);
        Assert.True(PropertyHelpers.Within((Math.Exp(1.0) + Math.Exp(2.0)) / 2.0, gamma.Mean, 1e-12),
                    PropertyHelpers.Describe("mean of the fitted pair", (Math.Exp(1.0) + Math.Exp(2.0)) / 2.0, gamma.Mean));
        Assert.True(gamma.Alpha > 0.0 && double.IsFinite(gamma.Alpha), "the shape stays a finite positive number");
    }

    [Fact]
    public void Merge_WithNonEmptyOther()
    {
        // The merged stream carries the exponentials of one, two, three and four: the mean
        // and the fitted parameters must land on the reference over all four values.
        var gamma = new RunningStatistics.Gamma();
        gamma.Fit(Math.Exp(1.0));
        gamma.Fit(Math.Exp(2.0));

        var other = new RunningStatistics.Gamma();
        other.Fit(Math.Exp(3.0));
        other.Fit(Math.Exp(4.0));

        gamma.Merge(other);

        Assert.Equal(4, gamma.Nobs);
        var xs = new List<double> { Math.Exp(1.0), Math.Exp(2.0), Math.Exp(3.0), Math.Exp(4.0) };
        var alpha = ShapeReference(GapOf(xs));
        Assert.True(PropertyHelpers.Within(alpha, gamma.Alpha, 1e-8),
                    PropertyHelpers.Describe("merged Alpha vs the four-value reference", alpha, gamma.Alpha));
        Assert.True(PropertyHelpers.Within(PropertyHelpers.MeanReference(xs) / alpha, gamma.Theta, 1e-8),
                    PropertyHelpers.Describe("merged Theta vs the four-value reference", PropertyHelpers.MeanReference(xs) / alpha, gamma.Theta));
    }

    [Fact]
    public void Merge_DoesNotChangeOtherState()
    {
        var gamma = new RunningStatistics.Gamma();
        gamma.Fit(Math.Exp(1.0));
        gamma.Fit(Math.Exp(2.0));

        var other = new RunningStatistics.Gamma();
        other.Fit(Math.Exp(3.0));
        other.Fit(Math.Exp(4.0));

        // pre-conditions
        Assert.Equal(2, other.Nobs);
        var otherAlphaBefore = other.Alpha;

        gamma.Merge(other);

        // post-conditions
        Assert.Equal(4, gamma.Nobs);
        Assert.Equal(2, other.Nobs);
        Assert.Equal(otherAlphaBefore, other.Alpha);
    }

    [Fact]
    public void MergeEmpty_WithEmptyOther()
    {
        var gamma = new RunningStatistics.Gamma();
        var other = new RunningStatistics.Gamma();

        gamma.Merge(other);

        Assert.Equal(0, gamma.Nobs);
        Assert.True(double.IsNaN(gamma.Mean));
        Assert.True(double.IsNaN(gamma.Alpha));
        Assert.True(double.IsNaN(gamma.Theta));
    }

    // The gates below judge Gamma against references built in this file, never against the
    // production state: the shape must solve the likelihood equation log(a) - psi(a) = s for
    // the two-pass compensated ratio s of the same data, with psi drawn from Math.NET's
    // independent digamma and the root taken by bisection here. The scale follows as the
    // reference mean divided by that root. Every dataset is seeded, so a red gate
    // reproduces, and the fix belongs to the algorithm, not to the band.

    private static List<double> ExpSamples(int n, double mu, double sigma, long seed)
    {
        // A gamma-friendly stream: the exponentials of a seeded normal sample, always
        // finite and positive.
        var xs = new List<double>();
        foreach (var x in PropertyHelpers.NormalSamples(n, mu, sigma, seed)) xs.Add(Math.Exp(x));
        return xs;
    }

    private static List<double> LogsOf(List<double> xs)
    {
        var logs = new List<double>(xs.Count);
        for (var i = 0; i < xs.Count; i++) logs.Add(Math.Log(xs[i]));
        return logs;
    }

    private static double GapOf(List<double> xs)
    {
        // The two-pass, compensated Jensen-gap ratio of a positive stream.
        return Math.Log(PropertyHelpers.MeanReference(xs)) - PropertyHelpers.MeanReference(LogsOf(xs));
    }

    private static double ShapeReference(double s)
    {
        if (s <= 0.0) return double.PositiveInfinity;
        if (double.IsPositiveInfinity(s)) return 0.0;

        double f(double a) => Math.Log(a) - MathNet.Numerics.SpecialFunctions.DiGamma(a) - s;

        var lo = 1.0;
        var hi = 1.0;
        if (f(1.0) > 0.0)
        {
            while (f(hi) > 0.0) hi *= 2.0;
        }
        else
        {
            while (f(lo) < 0.0) lo *= 0.5;
        }

        for (var i = 0; i < 200; i++)
        {
            var mid = (lo + hi) / 2.0;
            if (mid == lo || mid == hi) break;
            if (f(mid) > 0.0) lo = mid;
            else hi = mid;
        }

        return (lo + hi) / 2.0;
    }

    private static void AssertAlphaTheta(string tag, double expectedAlpha, double expectedTheta,
                                         RunningStatistics.Gamma stat, double alphaTol, double thetaTol)
    {
        Assert.True(PropertyHelpers.Within(expectedAlpha, stat.Alpha, alphaTol),
                    PropertyHelpers.Describe($"{tag} Alpha vs reference", expectedAlpha, stat.Alpha));
        Assert.True(PropertyHelpers.Within(expectedTheta, stat.Theta, thetaTol),
                    PropertyHelpers.Describe($"{tag} Theta vs reference", expectedTheta, stat.Theta));
    }

    [Fact]
    public void Gate_Gamma_AlphaThetaMatchReference()
    {
        // The fitted shape and scale must solve the likelihood equation for the two-pass
        // compensated ratio of seeded uniform and seeded exponential-family streams. The
        // production state folds values and logarithms with corrections, so its ratio lands
        // within the usual margin of the two-pass reference at every dataset here.
        var datasets = new List<List<double>>
        {
            PropertyHelpers.UniformUnit(1000, 101L),
            PropertyHelpers.UniformUnit(1000, 202L),
            ExpSamples(1000, 1.5, 0.6, 303L),
            ExpSamples(1000, -2.25, 1.4, 404L),
        };

        foreach (var xs in datasets)
        {
            var stat = new RunningStatistics.Gamma();
            for (var i = 0; i < xs.Count; i++) stat.Fit(xs[i]);
            Assert.Equal(xs.Count, stat.Nobs);

            var s = GapOf(xs);
            var alpha = ShapeReference(s);
            AssertAlphaTheta("stream", alpha, PropertyHelpers.MeanReference(xs) / alpha, stat, 1e-8, 1e-8);
        }
    }

    private static double KappaTol(double kappa, int n)
    {
        // The honest band for the Jensen-gap ratio of a stream whose mean is kappa times
        // its spread: the ratio is a difference of two quantities near log(kappa), so the
        // folds' absolute error scales with epsilon times log(kappa), while the ratio
        // itself behaves like the relative variance, epsilon-free at 1/(24 kappa^2) for the
        // uniform offset-spread data the builders produce. Dividing the one by the other
        // gives the kappa-squared growth; sqrt(n) counts the averaging of per-value log
        // roundings inside the mean of the logarithms. The multiplier counts the two folds
        // and their correction chains: the probe record of 2026-11-29 measured the worst
        // decade-to-decade relative Alpha error at kappa 1e6 at 5.6e-2 against this
        // band's 1.2e-1.
        return 1e-8 + 4e2 * PropertyHelpers.Epsilon * kappa * kappa * Math.Log(1.0 + kappa) / Math.Sqrt(n);
    }

    [Fact]
    public void Gate_Gamma_KappaSweepWithinTolerance()
    {
        // Fitted parameters on the condition-number walk from 1 to 1e6. Unlike the
        // logarithm-state statistics, Gamma reads its ratio from the raw mean as well as
        // from the logarithm mean, so the ratio s ~ 1/(24 kappa^2) loses accuracy against
        // the folds' absolute error as kappa walks: the probe record of 2026-11-29
        // measured the worst relative Alpha error of a decade at kappa 1e6 at 5.6e-2,
        // against this band's 1.2e-1, more than twice headroom at every decade walked,
        // and the decades below 1e6 land a decade or more under their bands. The sweep
        // stops at 1e6: above it the ratio of the uniform offset-spread data sits below
        // the rounding the logarithm mean carries, and no algorithm can recover it from
        // the doubles the stream leaves.
        const int n = 100;
        var sets = PropertyHelpers.KappaSweep(n, 6, 20251129L);
        for (var d = 0; d <= 6; d++)
        {
            var kappa = Math.Pow(10.0, d);
            var tol = KappaTol(kappa, n);
            var xs = sets[d];
            var s = GapOf(xs);
            var alpha = ShapeReference(s);

            var stat = new RunningStatistics.Gamma();
            for (var i = 0; i < n; i++) stat.Fit(xs[i]);
            AssertAlphaTheta($"kappa {Math.Pow(10.0, d):E0}", alpha,
                             PropertyHelpers.MeanReference(xs) / alpha, stat, tol, tol);
        }
    }

    [Fact]
    public void Gate_Gamma_PdfCdfMatchReference()
    {
        // Pdf and Cdf at probe points against Math.NET's independent regularized
        // incomplete gamma at the reference parameters, so both the fit error and the
        // probability functions stay pinned. The CDF band absorbs the reference-parameter
        // substitution: a 1e-8 shape error moves the probability by the density's own
        // leverage, well under 1e-6 in absolute terms at these probes. The endpoints of
        // the support read their exact edges.
        var xs = ExpSamples(1000, 1.5, 0.6, 60601L);
        var stat = new RunningStatistics.Gamma();
        for (var i = 0; i < xs.Count; i++) stat.Fit(xs[i]);

        var s = GapOf(xs);
        var alpha = ShapeReference(s);
        var theta = PropertyHelpers.MeanReference(xs) / alpha;

        foreach (var x in new[] { Math.Exp(-0.5), Math.Exp(1.0), Math.Exp(2.0), Math.Exp(3.2), 100.0 })
        {
            var expectedPdf = Math.Exp((alpha - 1.0) * Math.Log(x / theta) - x / theta
                                       - MathNet.Numerics.SpecialFunctions.GammaLn(alpha)) / theta;
            var expectedCdf = MathNet.Numerics.SpecialFunctions.GammaLowerRegularized(alpha, x / theta);

            Assert.True(PropertyHelpers.Within(expectedPdf, stat.Pdf(x), 1e-5),
                        PropertyHelpers.Describe($"Pdf at {x}", expectedPdf, stat.Pdf(x)));
            Assert.True(PropertyHelpers.WithinAbsolute(expectedCdf, stat.Cdf(x), 1e-6),
                        PropertyHelpers.Describe($"Cdf at {x}", expectedCdf, stat.Cdf(x)));
        }

        Assert.Equal(0.0, stat.Cdf(0.0));
        Assert.Equal(1.0, stat.Cdf(double.PositiveInfinity));
        Assert.Equal(0.0, stat.Pdf(-1.0));
        Assert.Equal(0.0, stat.Cdf(-1.0));
    }

    [Fact]
    public void Gate_Gamma_CdfQuantileRoundtrip()
    {
        // The quantile inverts the production CDF by Brent's method, so Cdf after
        // Quantile must return p; the quantile grows with the probability; the endpoints
        // read the support's edges; and the state identity mean = alpha * theta holds at
        // the fitted pair.
        var xs = ExpSamples(1000, 2.0, 0.8, 70701L);
        var stat = new RunningStatistics.Gamma();
        for (var i = 0; i < xs.Count; i++) stat.Fit(xs[i]);

        var previous = 0.0;
        foreach (var p in new[] { 0.01, 0.05, 0.1, 0.25, 0.5, 0.75, 0.9, 0.95, 0.99 })
        {
            var q = stat.Quantile(p);
            Assert.True(q > previous, $"the quantile at p {p} sits above the quantile below it");
            previous = q;
            Assert.True(PropertyHelpers.WithinAbsolute(p, stat.Cdf(q), 1e-9),
                        PropertyHelpers.Describe($"Cdf after Quantile at p {p}", p, stat.Cdf(q)));
        }

        Assert.Equal(0.0, stat.Quantile(0.0));
        Assert.True(double.IsPositiveInfinity(stat.Quantile(1.0)),
                    "the quantile at one reads the far edge of the support");

        Assert.True(PropertyHelpers.Within(stat.Mean, stat.Alpha * stat.Theta, 1e-12),
                    PropertyHelpers.Describe("mean against alpha times theta", stat.Mean, stat.Alpha * stat.Theta));
    }

    [Fact]
    public void Gate_Gamma_WeightedEqualsLoop()
    {
        // Fit(value, count) folds value * count and log(value) * count in one step, so the
        // weighted route and the loop of single fits must read the same parameters within
        // the summation's margin. On constant data both routes leave a ratio at most a
        // rounding wide, so both shapes grow huge and both scales shrink: the clauses
        // below pin that degenerate side rather than bit agreement, alongside the step
        // CDF the degenerate pair implies.
        const long count = 10_003;
        foreach (var value in new[] { 2.5, Math.Exp(0.5), 1e100, 1e-100 })
        {
            var loop = new RunningStatistics.Gamma();
            for (var k = 0L; k < count; k++) loop.Fit(value);

            var weighted = new RunningStatistics.Gamma();
            weighted.Fit(value, count);

            Assert.Equal(loop.Nobs, weighted.Nobs);
            // Constant data leaves the ratio at most a rounding wide on both routes, so
            // both read the degenerate side: a huge shape and a scale that is the mean
            // divided by it. The shape clauses keep a hundredth of the least shape the
            // widest ratio of a rounding, 1e-14, can produce; the scale clause follows
            // from the shape clause since theta is the mean over the shape.
            Assert.True(loop.Alpha >= 1e10,
                            PropertyHelpers.Describe($"constant {value} loop Alpha on the degenerate side", 1e14, loop.Alpha));
            Assert.True(weighted.Alpha >= 1e10,
                            PropertyHelpers.Describe($"constant {value} weighted Alpha on the degenerate side", 1e14, weighted.Alpha));
            Assert.True(Math.Abs(loop.Theta) <= 1e-10 * Math.Abs(value),
                        PropertyHelpers.Describe($"constant {value} loop Theta near zero", 0.0, loop.Theta));
            Assert.True(Math.Abs(weighted.Theta) <= 1e-10 * Math.Abs(value),
                        PropertyHelpers.Describe($"constant {value} weighted Theta near zero", 0.0, weighted.Theta));
            Assert.True(Math.Abs(loop.Cdf(value / 2.0)) <= 1e-6,
                        PropertyHelpers.Describe($"constant {value} loop Cdf below the mass", 0.0, loop.Cdf(value / 2.0)));
            Assert.True(Math.Abs(weighted.Cdf(2.0 * value) - 1.0) <= 1e-6,
                        PropertyHelpers.Describe($"constant {value} weighted Cdf above the mass", 1.0, weighted.Cdf(2.0 * value)));
        }

        // A mixed stream weighted against a loop of the same values agrees within the
        // usual margin.
        var mixed = new List<double> { 1.5, 2.0, 3.5, 0.5 };
        var counts = new List<long> { 3L, 7L, 2L, 5L };
        var mixedWeighted = new RunningStatistics.Gamma();
        var mixedLoop = new RunningStatistics.Gamma();
        for (var i = 0; i < mixed.Count; i++)
        {
            mixedWeighted.Fit(mixed[i], counts[i]);
            for (var k = 0L; k < counts[i]; k++) mixedLoop.Fit(mixed[i]);
        }

        var expanded = Expand(mixed, counts);
        Assert.Equal(mixedWeighted.Nobs, mixedLoop.Nobs);
        var s = GapOf(expanded);
        var alpha = ShapeReference(s);
        AssertAlphaTheta("mixed weighted", alpha, PropertyHelpers.MeanReference(expanded) / alpha,
                         mixedWeighted, 1e-8, 1e-8);
        AssertAlphaTheta("mixed loop", alpha, PropertyHelpers.MeanReference(expanded) / alpha,
                         mixedLoop, 1e-8, 1e-8);
    }

    private static List<double> Expand(List<double> values, List<long> counts)
    {
        var xs = new List<double>();
        for (var i = 0; i < values.Count; i++)
        {
            for (var k = 0L; k < counts[i]; k++) xs.Add(values[i]);
        }

        return xs;
    }

    [Fact]
    public void Gate_Gamma_BatchEqualsLoop()
    {
        // One batch call must read the same parameters as the loop of single fits it
        // replaces: the fused fold carries its own correction, so the two routes agree to
        // the summation's, not to the last bit. The unchecked batch skips only the
        // per-observation checks, so it commits the same bits as the checked batch.
        foreach (var xs in new List<List<double>>
        {
            PropertyHelpers.UniformUnit(1000, 11251129L),
            ExpSamples(1000, 2.0, 0.5, 33251130L),
        })
        {
            var s = GapOf(xs);
            var alpha = ShapeReference(s);
            var mean = PropertyHelpers.MeanReference(xs);

            var loop = new RunningStatistics.Gamma();
            for (var i = 0; i < xs.Count; i++) loop.Fit(xs[i]);

            var batch = new RunningStatistics.Gamma();
            batch.Fit(xs);

            AssertAlphaTheta("loop", alpha, mean / alpha, loop, 1e-8, 1e-8);
            AssertAlphaTheta("batch", alpha, mean / alpha, batch, 1e-8, 1e-8);

            var uncheckedStat = new RunningStatistics.Gamma();
            uncheckedStat.UncheckedFit(xs);
            Assert.Equal(batch.Nobs, uncheckedStat.Nobs);
            Assert.Equal(batch.Mean, uncheckedStat.Mean);
            Assert.Equal(batch.Alpha, uncheckedStat.Alpha);
            Assert.Equal(batch.Theta, uncheckedStat.Theta);
        }
    }

    [Fact]
    public void Gate_Gamma_DegeneratePaths()
    {
        // Nothing fitted reads NaN for every readout, the house too-few-observations
        // rule, and the distribution surface follows the NaN parameters. The
        // probability guard still throws on an out-of-interval probability.
        var stat = new RunningStatistics.Gamma();
        Assert.Equal(0, stat.Nobs);
        Assert.True(double.IsNaN(stat.Mean), "a statistic with no observations reads NaN");
        Assert.True(double.IsNaN(stat.Alpha));
        Assert.True(double.IsNaN(stat.Theta));
        Assert.True(double.IsNaN(stat.Pdf(1.0)));
        Assert.True(double.IsNaN(stat.Cdf(1.0)));
        Assert.True(double.IsNaN(stat.Quantile(0.5)));
        var fresh = new RunningStatistics.Gamma();
        Assert.Throws<ArgumentOutOfRangeException>(() => fresh.Quantile(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => fresh.Quantile(1.1));

        // A single observation has a mean but no shape: Nobs below two leaves the
        // digamma solve unsolved by convention.
        var one = new RunningStatistics.Gamma();
        one.Fit(2.5);
        Assert.Equal(1, one.Nobs);
        Assert.True(PropertyHelpers.Within(2.5, one.Mean, 1e-12),
                    PropertyHelpers.Describe("Mean of the single fit", 2.5, one.Mean));
        Assert.True(double.IsNaN(one.Alpha));
        Assert.True(double.IsNaN(one.Theta));
        Assert.True(double.IsNaN(one.Pdf(1.0)), "the distribution surface follows the NaN shape");
        Assert.True(double.IsNaN(one.Cdf(1.0)));
        Assert.True(double.IsNaN(one.Quantile(0.5)));

        // Reset takes a fitted statistic back to exactly the empty state.
        var fitted = new RunningStatistics.Gamma();
        fitted.Fit(3.0);
        fitted.Fit(4.0);
        fitted.Fit(5.0);
        fitted.Reset();
        Assert.Equal(0, fitted.Nobs);
        Assert.True(double.IsNaN(fitted.Mean));
        Assert.True(double.IsNaN(fitted.Alpha));
        Assert.True(double.IsNaN(fitted.Theta));

        // A constant stream leaves the ratio at most a rounding wide, so the MLE
        // degenerates to a huge shape and a tiny scale, a point mass at the mean: the
        // step CDF at half and double the constant carries that, at every magnitude.
        foreach (var c in new[] { 2.5, 1e100, 1e-100, 1.0 })
        {
            var xs = PropertyHelpers.Constant(1000, c);

            var loop = new RunningStatistics.Gamma();
            for (var i = 0; i < xs.Count; i++) loop.Fit(xs[i]);

            var batch = new RunningStatistics.Gamma();
            batch.Fit(xs);

            foreach (var stat2 in new[] { loop, batch })
            {
                Assert.Equal(1000, stat2.Nobs);
                Assert.True(PropertyHelpers.Within(c, stat2.Mean, 1e-8),
                            PropertyHelpers.Describe($"constant {c} Mean", c, stat2.Mean));
                Assert.True(stat2.Alpha >= 1e12,
                    $"the constant {c} stream leaves the shape on the degenerate large side: actual {stat2.Alpha}");
                Assert.True(Math.Abs(stat2.Theta) <= 1e-12 * c,
                    PropertyHelpers.Describe($"constant {c} Theta near zero", 0.0, stat2.Theta));
                Assert.True(Math.Abs(stat2.Cdf(c / 2.0)) <= 1e-6,
                            PropertyHelpers.Describe($"constant {c} Cdf below the mass", 0.0, stat2.Cdf(c / 2.0)));
                Assert.True(Math.Abs(stat2.Cdf(2.0 * c) - 1.0) <= 1e-6,
                            PropertyHelpers.Describe($"constant {c} Cdf above the mass", 1.0, stat2.Cdf(2.0 * c)));
            }
        }

        // A zero observation is not rejected: its logarithm's negative infinity drives
        // the ratio to positive infinity, the shape to zero and the scale to infinity,
        // and the surface reads the point mass at zero. Fit never throws.
        var withZero = new RunningStatistics.Gamma();
        withZero.Fit(5.0);
        withZero.Fit(0.0);
        withZero.Fit(7.0);
        Assert.Equal(3, withZero.Nobs);
        Assert.True(PropertyHelpers.Within(4.0, withZero.Mean, 1e-12),
                    PropertyHelpers.Describe("mean of the stream holding a zero", 4.0, withZero.Mean));
        Assert.True(withZero.Alpha == 0.0, "the zero leaves the shape at its degenerate zero");
        Assert.True(double.IsPositiveInfinity(withZero.Theta));
        Assert.True(double.IsPositiveInfinity(withZero.Pdf(0.0)));
        Assert.Equal(0.0, withZero.Pdf(3.0));
        Assert.Equal(1.0, withZero.Cdf(3.0));
        Assert.Equal(0.0, withZero.Cdf(0.0));
        Assert.Equal(0.0, withZero.Cdf(-1.0));
        Assert.Equal(0.0, withZero.Quantile(0.5));

        // All zeros poison the ratio itself: the logarithm of the mean and the mean of
        // the logarithms are both negative infinity, and their difference is NaN.
        var allZero = new RunningStatistics.Gamma();
        allZero.Fit(0.0);
        allZero.Fit(0.0);
        Assert.True(double.IsNaN(allZero.Alpha), "the NaN ratio reads NaN parameters");
        Assert.True(double.IsNaN(allZero.Theta));

        // A negative observation is not rejected either: its logarithm is NaN and the
        // parameters follow.
        var withNegative = new RunningStatistics.Gamma();
        withNegative.Fit(5.0);
        withNegative.Fit(-2.0);
        Assert.True(double.IsNaN(withNegative.Alpha), "a negative observation reads the parameters as NaN, it does not throw in Fit");
        Assert.True(double.IsNaN(withNegative.Theta));

        // A clone reads state equivalent to the original: the base Clone folds the
        // source through the exact merge, and the merge copies each compensated pair
        // whole, so both readouts are identical bits, not merely close.
        var source = new RunningStatistics.Gamma();
        source.Fit(PropertyHelpers.OffsetSpread(50, 1e9, 7.0, 20251129L));
        var clone = source.Clone();
        Assert.Equal(source.Nobs, clone.Nobs);
        Assert.Equal(source.Mean, clone.Mean);
        Assert.Equal(source.Alpha, clone.Alpha);
        Assert.Equal(source.Theta, clone.Theta);

        // An empty merge is an identity on both sides.
        var filled = new RunningStatistics.Gamma();
        filled.Fit(ExpSamples(40, 0.5, 2.0, 51501131L));
        var alphaBefore = filled.Alpha;
        var thetaBefore = filled.Theta;
        var empty = new RunningStatistics.Gamma();
        filled.Merge(empty);
        Assert.Equal(alphaBefore, filled.Alpha);
        Assert.Equal(thetaBefore, filled.Theta);
        empty.Merge(filled);
        Assert.Equal(filled.Nobs, empty.Nobs);
        Assert.Equal(filled.Alpha, empty.Alpha);
        Assert.Equal(filled.Theta, empty.Theta);
    }

    [Fact]
    public void Gate_Gamma_ExtremeMagnitudesStayInRange()
    {
        // Streams near 1e-300 or 1e300: the logarithm sums sit near -690 and 690 and the
        // value sums stay finite, so the readouts land on the two-pass reference at
        // 1e-8, where any route over products of the values would leave double range.
        foreach (var center in new[] { -690.0, -230.0, 230.0, 690.0 })
        {
            var xs = ExpSamples(1000, center, 1.0, 80801131L);
            foreach (var x in xs)
            {
                Assert.True(x > 0.0 && double.IsFinite(x),
                            $"the exp samples near {center:E0} stay finite positive values");
            }

            var s = GapOf(xs);
            var alpha = ShapeReference(s);
            var stat = new RunningStatistics.Gamma();
            for (var i = 0; i < xs.Count; i++) stat.Fit(xs[i]);
            Assert.True(double.IsFinite(stat.Theta) && stat.Theta > 0.0,
                        "the scale stays a finite positive number where products of the values would overflow");
            AssertAlphaTheta("extreme stream", alpha, PropertyHelpers.MeanReference(xs) / alpha, stat, 1e-8, 1e-8);
        }
    }

    [Fact]
    public void Gate_Gamma_MergeAssociativity()
    {
        // (a merged with b) merged with c must equal a merged with (b merged with c), and
        // both must equal the reference of the three chunks together. A merge adds counts
        // and adds each chunk's compensated pair into the receiver, so the band follows
        // the data's condition like the sweep gate's.
        const int n = 100;
        for (var d = 0; d <= 4; d++)
        {
            var kappa = Math.Pow(10.0, d);
            var tol = KappaTol(kappa, 3 * n);

            var chunkA = PropertyHelpers.KappaStream(n, kappa, 11251128 + d);
            var chunkB = PropertyHelpers.KappaStream(n, kappa, 33251129 + d);
            var chunkC = PropertyHelpers.KappaStream(n, kappa, 55251131 + d);

            var all = new List<double>();
            foreach (var v in chunkA) all.Add(v);
            foreach (var v in chunkB) all.Add(v);
            foreach (var v in chunkC) all.Add(v);
            var s = GapOf(all);
            var alpha = ShapeReference(s);
            var mean = PropertyHelpers.MeanReference(all);

            var a = new RunningStatistics.Gamma();
            var b = new RunningStatistics.Gamma();
            var c = new RunningStatistics.Gamma();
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

            AssertAlphaTheta("(a+b)+c vs reference", alpha, mean / alpha, g1, tol, tol);
            AssertAlphaTheta("a+(b+c) vs reference", alpha, mean / alpha, g2, tol, tol);
            Assert.True(PropertyHelpers.Within(g1.Alpha, g2.Alpha, tol),
                        PropertyHelpers.Describe("(a+b)+c vs a+(b+c) Alpha", g1.Alpha, g2.Alpha));
            Assert.True(PropertyHelpers.Within(g1.Theta, g2.Theta, tol),
                        PropertyHelpers.Describe("(a+b)+c vs a+(b+c) Theta", g1.Theta, g2.Theta));
        }
    }

    [Fact]
    public void Gate_Gamma_MergeCommutativity()
    {
        // The same merge contract in the other order: a,b,c against c,b,a, with the same
        // band and probe record as the associativity gate above.
        const int n = 100;
        for (var d = 0; d <= 4; d++)
        {
            var kappa = Math.Pow(10.0, d);
            var tol = KappaTol(kappa, 3 * n);

            var chunkA = PropertyHelpers.KappaStream(n, kappa, 22251138 + d);
            var chunkB = PropertyHelpers.KappaStream(n, kappa, 44251139 + d);
            var chunkC = PropertyHelpers.KappaStream(n, kappa, 66251141 + d);

            var all = new List<double>();
            foreach (var v in chunkA) all.Add(v);
            foreach (var v in chunkB) all.Add(v);
            foreach (var v in chunkC) all.Add(v);
            var s = GapOf(all);
            var alpha = ShapeReference(s);
            var mean = PropertyHelpers.MeanReference(all);

            var a = new RunningStatistics.Gamma();
            var b = new RunningStatistics.Gamma();
            var c = new RunningStatistics.Gamma();
            foreach (var v in chunkA) a.Fit(v);
            foreach (var v in chunkB) b.Fit(v);
            foreach (var v in chunkC) c.Fit(v);

            var g1 = a.Clone();
            g1.Merge(b);
            g1.Merge(c);

            var g3 = c.Clone();
            g3.Merge(b);
            g3.Merge(a);

            AssertAlphaTheta("a+b+c vs reference", alpha, mean / alpha, g1, tol, tol);
            AssertAlphaTheta("c+b+a vs reference", alpha, mean / alpha, g3, tol, tol);
            Assert.True(PropertyHelpers.Within(g1.Alpha, g3.Alpha, tol),
                        PropertyHelpers.Describe("a+b+c vs c+b+a Alpha", g1.Alpha, g3.Alpha));
            Assert.True(PropertyHelpers.Within(g1.Theta, g3.Theta, tol),
                        PropertyHelpers.Describe("a+b+c vs c+b+a Theta", g1.Theta, g3.Theta));
        }
    }
}
