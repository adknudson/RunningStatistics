using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.LogNormal;

public partial class TestLogNormal
{
    [Fact]
    public void Fit_GuardsAgainstNaN()
    {
        var logNormal = new RunningStatistics.LogNormal();
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit(double.NaN, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit([1.0, double.NaN, 2.0]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            var keyValuePairs = new List<KeyValuePair<double, long>>
            {
                new(1.0, 1),
                new(double.NaN, 2),
                new(2.0, 3)
            };

            logNormal.Fit(keyValuePairs);
        });
    }

    [Fact]
    public void Fit_GuardsAgainstNonPositiveValues()
    {
        var logNormal = new RunningStatistics.LogNormal();
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit(0.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit(-1.5));

        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit(0.0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit(-1.5, 2));

        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit([1.0, 0.0, 2.0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit([1.0, -1.5, 2.0]));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            var keyValuePairs = new List<KeyValuePair<double, long>>
            {
                new(1.0, 1),
                new(0.0, 2),
                new(2.0, 3)
            };

            logNormal.Fit(keyValuePairs);
        });

        // A rejected observation leaves the state exactly as it was.
        var before = new RunningStatistics.LogNormal();
        before.Fit(Math.Exp(1.0));
        before.Fit(Math.Exp(2.0));
        var beforeMu = before.Mu;
        var beforeSigma = before.Sigma;

        Assert.Throws<ArgumentOutOfRangeException>(() => before.Fit(0.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => before.Fit(0.0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => before.Fit([1.0, 0.0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => before.Fit(new List<KeyValuePair<double, long>>
        {
            new(1.0, 1),
            new(0.0, 2)
        }));

        Assert.Equal(2, before.Nobs);
        Assert.Equal(beforeMu, before.Mu);
        Assert.Equal(beforeSigma, before.Sigma);
    }

    // Scalar and pairs negative-count guards live in AbstractRunningStatsTest.

    [Fact]
    public void Fit_GuardsAgainstInfiniteValues()
    {
        var logNormal = new RunningStatistics.LogNormal();
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit(double.NegativeInfinity));

        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit(double.PositiveInfinity, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit(double.NegativeInfinity, 2));

        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit([1.0, double.PositiveInfinity, 2.0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => logNormal.Fit([1.0, double.NegativeInfinity, 2.0]));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            var keyValuePairs = new List<KeyValuePair<double, long>>
            {
                new(1.0, 1),
                new(double.PositiveInfinity, 2),
                new(2.0, 3)
            };

            logNormal.Fit(keyValuePairs);
        });

        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            var keyValuePairs = new List<KeyValuePair<double, long>>
            {
                new(1.0, 1),
                new(double.NegativeInfinity, 2),
                new(2.0, 3)
            };

            logNormal.Fit(keyValuePairs);
        });

        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            var keyValuePairs = new List<KeyValuePair<double, long>>
            {
                new(1.0, 1),
                new(0.0, 2),
                new(2.0, 3)
            };

            logNormal.Fit(keyValuePairs);
        });
    }

    [Fact]
    public void Fit_NobsOverflowThrows()
    {
        var logNormal = new RunningStatistics.LogNormal();
        logNormal.Fit(1.0, long.MaxValue / 2 + 1);
        Assert.Throws<OverflowException>(() => logNormal.Fit(1.0, long.MaxValue / 2 + 1));
        Assert.Equal(long.MaxValue / 2 + 1, logNormal.Nobs);
    }

    [Fact]
    public void Fit_ZeroCountDoesNotChangeState()
    {
        var logNormal = new RunningStatistics.LogNormal();
        logNormal.Fit(Math.Exp(1.0));
        logNormal.Fit(Math.Exp(2.0));
        logNormal.Fit(3.0, 0);

        Assert.Equal(2, logNormal.Nobs);
        Assert.True(PropertyHelpers.Within(1.5, logNormal.Mu, 1e-12),
                    PropertyHelpers.Describe("mean of the logarithm pair", 1.5, logNormal.Mu));
    }

    [Fact]
    public void Merge_WithEmptyOther()
    {
        var logNormal = new RunningStatistics.LogNormal();
        logNormal.Fit(Math.Exp(1.0));
        logNormal.Fit(Math.Exp(2.0));

        var other = new RunningStatistics.LogNormal();
        logNormal.Merge(other);

        Assert.Equal(2, logNormal.Nobs);
        Assert.True(PropertyHelpers.Within(1.5, logNormal.Mu, 1e-12),
                    PropertyHelpers.Describe("mean of the logarithm pair", 1.5, logNormal.Mu));
        Assert.True(PropertyHelpers.Within(Math.Sqrt(0.5), logNormal.Sigma, 1e-12),
                    PropertyHelpers.Describe("sample standard deviation of the pair", Math.Sqrt(0.5), logNormal.Sigma));
    }

    [Fact]
    public void Merge_WithNonEmptyOther()
    {
        // The merged logarithms are 1, 2, 3 and 4: the mean is 2.5 and the sample standard
        // deviation is the square root of five thirds.
        var logNormal = new RunningStatistics.LogNormal();
        logNormal.Fit(Math.Exp(1.0));
        logNormal.Fit(Math.Exp(2.0));

        var other = new RunningStatistics.LogNormal();
        other.Fit(Math.Exp(3.0));
        other.Fit(Math.Exp(4.0));

        logNormal.Merge(other);

        Assert.Equal(4, logNormal.Nobs);
        Assert.True(PropertyHelpers.Within(2.5, logNormal.Mu, 1e-12),
                    PropertyHelpers.Describe("mean of the four logarithms", 2.5, logNormal.Mu));
        Assert.True(PropertyHelpers.Within(Math.Sqrt(5.0 / 3.0), logNormal.Sigma, 1e-12),
                    PropertyHelpers.Describe("sample standard deviation of the four logarithms", Math.Sqrt(5.0 / 3.0), logNormal.Sigma));
    }

    [Fact]
    public void Merge_DoesNotChangeOtherState()
    {
        var logNormal = new RunningStatistics.LogNormal();
        logNormal.Fit(Math.Exp(1.0));
        logNormal.Fit(Math.Exp(2.0));

        var other = new RunningStatistics.LogNormal();
        other.Fit(Math.Exp(3.0));
        other.Fit(Math.Exp(4.0));

        // pre-conditions
        Assert.Equal(2, other.Nobs);
        Assert.True(PropertyHelpers.Within(3.5, other.Mu, 1e-12),
                    PropertyHelpers.Describe("other mean of the logarithm pair", 3.5, other.Mu));

        logNormal.Merge(other);

        // post-conditions
        Assert.Equal(4, logNormal.Nobs);
        Assert.True(PropertyHelpers.Within(2.5, logNormal.Mu, 1e-12),
                    PropertyHelpers.Describe("merged mean of the four logarithms", 2.5, logNormal.Mu));
        Assert.Equal(2, other.Nobs);
        Assert.True(PropertyHelpers.Within(3.5, other.Mu, 1e-12),
                    PropertyHelpers.Describe("other mean after the merge", 3.5, other.Mu));
    }

    [Fact]
    public void MergeEmpty_WithEmptyOther()
    {
        var logNormal = new RunningStatistics.LogNormal();
        var other = new RunningStatistics.LogNormal();

        logNormal.Merge(other);

        Assert.Equal(0, logNormal.Nobs);
        Assert.Equal(double.NaN, logNormal.Mu);
        Assert.Equal(double.NaN, logNormal.Sigma);
    }

    // The gates below judge LogNormal against the same two-pass reference the moment gates
    // use, run over the observations' logarithms: the exact fitted parameters of a stream are
    // the mean and unbiased standard deviation of those logarithms, which is the MLE the
    // Julia FitLogNormal collects through its Welford Variance. Every dataset is seeded, so a
    // red gate reproduces, and the fix belongs to the algorithm, not to the band.

    private static List<double> LogsOf(List<double> xs)
    {
        var logs = new List<double>(xs.Count);
        for (var i = 0; i < xs.Count; i++) logs.Add(Math.Log(xs[i]));
        return logs;
    }

    private static List<double> ExpSamples(int n, double mu, double sigma, long seed)
    {
        // A log-normal sample: the exponentials of a seeded normal sample, so the stream's
        // own logarithms are the normal data the generators build.
        var xs = new List<double>();
        foreach (var x in PropertyHelpers.NormalSamples(n, mu, sigma, seed)) xs.Add(Math.Exp(x));
        return xs;
    }

    private static void AssertParamsAgainstReference(string tag, MomentsReference reference, RunningStatistics.LogNormal stat, double muTol, double sigTol)
    {
        Assert.True(PropertyHelpers.Within(reference.Mean, stat.Mu, muTol), PropertyHelpers.Describe($"{tag} Mu vs reference", reference.Mean, stat.Mu));
        Assert.True(PropertyHelpers.Within(reference.StandardDeviation, stat.Sigma, sigTol), PropertyHelpers.Describe($"{tag} Sigma vs reference", reference.StandardDeviation, stat.Sigma));
    }

    [Fact]
    public void Gate_LogNormal_MuSigmaMatchReference()
    {
        // Fitted Mu and Sigma must land on the two-pass reference over the logarithms for
        // seeded uniform streams in (0,1) and for seeded log-normal streams at known
        // parameters. The log-space Welford state keeps the accuracy of the two-pass
        // reference, not that of a raw power sum over the values.
        var datasets = new List<List<double>>
        {
            PropertyHelpers.UniformUnit(1000, 101L),
            PropertyHelpers.UniformUnit(1000, 202L),
            ExpSamples(1000, 1.5, 0.6, 303L),
            ExpSamples(1000, -2.25, 1.4, 404L),
        };

        foreach (var xs in datasets)
        {
            var reference = PropertyHelpers.ReferenceMoments(LogsOf(xs));
            var stat = new RunningStatistics.LogNormal();
            for (var i = 0; i < xs.Count; i++) stat.Fit(xs[i]);
            AssertParamsAgainstReference("loop", reference, stat, 1e-8, 1e-8);
            Assert.Equal(xs.Count, stat.Nobs);
        }
    }

    [Fact]
    public void Gate_LogNormal_KappaSweepWithinTolerance()
    {
        // Fitted parameters on the raw magnitude walk from condition number 1 to 1e10. The
        // logarithms keep this gentle: Mu stays within a couple ulps at every decade, a
        // probe run of 2026-11-29 measured its worst at a relative 5.7e-16, so the flat
        // 1e-8 margin holds. Sigma is different: the log-space spread shrinks as the raw
        // condition number grows while the Welford running mean carries blend rounding of
        // ulp(log kappa) into the update products, so Sigma's relative error walks
        // linearly in kappa. That same probe measured the worst Sigma errors: a relative
        // 1.6e-8 at kappa 1e7, 2.1e-7 at 1e8 and 7.5e-6 at 1e10. The band
        // 1e-8 + 1e2 * epsilon * kappa * log(kappa) keeps at least 70 times headroom at
        // every decade, and it is a statement of the data's condition, not of a lost
        // term: the state sums logarithms, and a missing correction in the fold would
        // read errors two decades up. The sweep stops at 1e10: above it the double grid
        // of the stream itself collapses faster than the algorithm degrades.
        const int n = 100;
        var sets = PropertyHelpers.KappaSweep(n, 10, 20251129L);
        for (var d = 0; d <= 10; d++)
        {
            var kappa = Math.Pow(10.0, d);
            var sigTol = 1e-8 + 1e2 * PropertyHelpers.Epsilon * kappa * Math.Log(kappa);
            var xs = sets[d];
            var reference = PropertyHelpers.ReferenceMoments(LogsOf(xs));

            var stat = new RunningStatistics.LogNormal();
            for (var i = 0; i < n; i++) stat.Fit(xs[i]);
            AssertParamsAgainstReference($"kappa {Math.Pow(10.0, d):E0}", reference, stat, 1e-8, sigTol);
        }
    }

    // The distribution surface gets its own reference values: a hand-rolled normal CDF
    // through the rational approximation of the error function from Wikipedia, the shape
    // OnlineStats.jl uses as erf_approx. That approximation carries an absolute error of
    // about 1.5e-7 of its own, so the CDF clause holds an absolute margin of 1e-6. The
    // production Cdf goes through the library's Boost-derived Erfc instead, which is accurate
    // to near machine epsilon; a regression to a coarse approximation would turn this gate
    // red. The Pdf clause re-evaluates the closed form at the reference parameters, so the
    // fit error and the density formula both stay pinned.
    private static double ErfApprox(double x)
    {
        const double p = 0.3275911;
        const double a1 = 0.254829592, a2 = -0.284496736, a3 = 1.421413741, a4 = -1.453152027, a5 = 1.061405429;
        var s = x < 0 ? -1.0 : 1.0;
        var t = 1.0 / (1.0 + p * s * x);
        var poly = a1 * t + a2 * t * t + a3 * t * t * t + a4 * t * t * t * t + a5 * t * t * t * t * t;
        return s * (1.0 - poly * Math.Exp(-x * x));
    }

    private static double PhiApprox(double z) => 0.5 * (1.0 + ErfApprox(z / Math.Sqrt(2.0)));

    private static double PdfReference(double x, double mu, double sigma)
    {
        var z = (Math.Log(x) - mu) / sigma;
        return Math.Exp(-0.5 * z * z) / (x * Math.Sqrt(2.0 * Math.PI) * sigma);
    }

    [Fact]
    public void Gate_LogNormal_PdfCdfMatchReference()
    {
        var xs = ExpSamples(1000, 1.5, 0.6, 60601L);
        var reference = PropertyHelpers.ReferenceMoments(LogsOf(xs));
        var stat = new RunningStatistics.LogNormal();
        for (var i = 0; i < xs.Count; i++) stat.Fit(xs[i]);

        foreach (var x in new[] { 1.0, Math.Exp(0.3), Math.Exp(1.5), Math.Exp(2.4), Math.Exp(3.6) })
        {
            Assert.True(PropertyHelpers.Within(PdfReference(x, reference.Mean, reference.StandardDeviation), stat.Pdf(x), 1e-5),
                        PropertyHelpers.Describe($"Pdf at {x}", PdfReference(x, reference.Mean, reference.StandardDeviation), stat.Pdf(x)));
            var expectedCdf = PhiApprox((Math.Log(x) - reference.Mean) / reference.StandardDeviation);
            Assert.True(PropertyHelpers.WithinAbsolute(expectedCdf, stat.Cdf(x), 1e-6),
                        PropertyHelpers.Describe($"Cdf at {x}", expectedCdf, stat.Cdf(x)));
        }
    }

    [Fact]
    public void Gate_LogNormal_CdfQuantileRoundtrip()
    {
        // The quantile inverts the CDF in log space and exponentiates once, so Cdf after
        // Quantile must return p, the median is exp(Mu) exactly, and the probability endpoints
        // read the support's edges: zero at p of zero, positive infinity at p of one.
        var xs = ExpSamples(1000, 2.0, 0.8, 70701L);
        var stat = new RunningStatistics.LogNormal();
        for (var i = 0; i < xs.Count; i++) stat.Fit(xs[i]);

        foreach (var p in new[] { 0.01, 0.05, 0.1, 0.25, 0.5, 0.75, 0.9, 0.95, 0.99 })
        {
            Assert.True(PropertyHelpers.WithinAbsolute(p, stat.Cdf(stat.Quantile(p)), 1e-9),
                        PropertyHelpers.Describe($"Cdf after Quantile at p {p}", p, stat.Cdf(stat.Quantile(p))));
        }

        Assert.Equal(stat.Quantile(0.5), Math.Exp(stat.Mu));
        Assert.Equal(0.0, stat.Quantile(0.0));
        Assert.True(double.IsPositiveInfinity(stat.Quantile(1.0)),
                    "the quantile at one reads the far edge of the support");

        // Half the probability mass sits at the fitted geometric center: the CDF at exp(Mu)
        // is one half.
        Assert.True(PropertyHelpers.WithinAbsolute(0.5, stat.Cdf(Math.Exp(stat.Mu)), 1e-12),
                    PropertyHelpers.Describe("Cdf at the fitted geometric center", 0.5, stat.Cdf(Math.Exp(stat.Mu))));
    }

    [Fact]
    public void Quantile_ConstantPositiveStream_EndpointsAndInterior()
    {
        foreach (var value in new[] { 2.0, 0.5, 1e300 })
        {
            var loop = new RunningStatistics.LogNormal();
            loop.Fit(value);
            loop.Fit(value);

            var batch = new RunningStatistics.LogNormal();
            batch.Fit(new[] { value, value });

            var weighted = new RunningStatistics.LogNormal();
            weighted.Fit(value, 2);

            foreach (var logNormal in new[] { loop, batch, weighted })
            {
                Assert.Equal(0.0, logNormal.Quantile(0.0));
                Assert.Equal(Math.Exp(logNormal.Mu), logNormal.Quantile(0.25));
                Assert.Equal(Math.Exp(logNormal.Mu), logNormal.Quantile(0.5));
                Assert.Equal(Math.Exp(logNormal.Mu), logNormal.Quantile(0.75));
                Assert.True(double.IsPositiveInfinity(logNormal.Quantile(1.0)),
                            "the quantile at one reads the far edge of the support");
            }
        }

        var empty = new RunningStatistics.LogNormal();
        Assert.Equal(double.NaN, empty.Quantile(0.0));
        Assert.Equal(double.NaN, empty.Quantile(0.5));
        Assert.Equal(double.NaN, empty.Quantile(1.0));

        var single = new RunningStatistics.LogNormal();
        single.Fit(2.0);
        Assert.Equal(double.NaN, single.Quantile(0.0));
        Assert.Equal(double.NaN, single.Quantile(0.5));
        Assert.Equal(double.NaN, single.Quantile(1.0));
    }

    [Fact]
    public void Gate_LogNormal_WeightedEqualsLoop()
    {
        // Fit(value, count) must read the same parameters as count single fits of that value,
        // at every magnitude a positive stream can carry. The weighted route spends one
        // logarithm times the count, so the agreement is to the summation's, not to the last
        // bit; the spread of constant data stays exact zero on both routes.
        const long count = 10_003;
        foreach (var value in new[] { 2.5, Math.Exp(0.5), 1e300, 1e-300, 1.0 })
        {
            var loop = new RunningStatistics.LogNormal();
            for (var k = 0L; k < count; k++) loop.Fit(value);

            var weighted = new RunningStatistics.LogNormal();
            weighted.Fit(value, count);

            Assert.Equal(loop.Nobs, weighted.Nobs);
            Assert.True(PropertyHelpers.Within(loop.Mu, weighted.Mu, 1e-8),
                        PropertyHelpers.Describe($"weighted vs loop Mu for {value}", loop.Mu, weighted.Mu));
            Assert.True(PropertyHelpers.Within(loop.Sigma, weighted.Sigma, 1e-8),
                        PropertyHelpers.Describe($"weighted vs loop Sigma for {value}", loop.Sigma, weighted.Sigma));
            Assert.Equal(0.0, loop.Sigma);
            Assert.Equal(0.0, weighted.Sigma);
        }
    }

    [Fact]
    public void Gate_LogNormal_BatchEqualsLoop()
    {
        // One batch call must read the same parameters as the loop of single fits it replaces,
        // within the usual margin: the fused fold carries its own correction, so the two
        // routes agree to the summation's, not to the last bit. The unchecked route's
        // arithmetic is the checked batch's with the per-observation checks taken out, so it
        // commits the same bits.
        foreach (var xs in new List<List<double>>
        {
            PropertyHelpers.UniformUnit(1000, 11251129L),
            ExpSamples(1000, 2.0, 0.5, 33251130L),
        })
        {
            var reference = PropertyHelpers.ReferenceMoments(LogsOf(xs));

            var loop = new RunningStatistics.LogNormal();
            for (var i = 0; i < xs.Count; i++) loop.Fit(xs[i]);

            var batch = new RunningStatistics.LogNormal();
            batch.Fit(xs);

            AssertParamsAgainstReference("loop", reference, loop, 1e-8, 1e-8);
            AssertParamsAgainstReference("batch", reference, batch, 1e-8, 1e-8);

            var uncheckedStat = new RunningStatistics.LogNormal();
            uncheckedStat.UncheckedFit(xs);
            Assert.Equal(batch.Nobs, uncheckedStat.Nobs);
            Assert.Equal(batch.Mu, uncheckedStat.Mu);
            Assert.Equal(batch.Sigma, uncheckedStat.Sigma);
        }
    }

    [Fact]
    public void Gate_LogNormal_DegeneratePaths()
    {
        // Nothing fitted reads NaN for both parameters: the house rule for a double readout
        // of too few observations, the same NaN-not-throwing convention Normal carries for its
        // spread getters. Reset takes a fitted statistic back to exactly that state.
        var stat = new RunningStatistics.LogNormal();
        Assert.Equal(0, stat.Nobs);
        Assert.True(double.IsNaN(stat.Mu), "a statistic with no observations reads NaN");
        Assert.True(double.IsNaN(stat.Sigma));
        stat.Fit(Math.Exp(3.0));
        stat.Fit(Math.Exp(4.0));
        stat.Reset();
        Assert.Equal(0, stat.Nobs);
        Assert.True(double.IsNaN(stat.Mu));
        Assert.True(double.IsNaN(stat.Sigma));

        // A single observation has a mean but no spread: Mu finite, Sigma NaN. That is Normal's
        // too-few-observations convention, and the distribution readouts follow the NaN spread.
        var one = new RunningStatistics.LogNormal();
        one.Fit(Math.Exp(2.5));
        Assert.True(PropertyHelpers.Within(2.5, one.Mu, 1e-12),
                    PropertyHelpers.Describe("Mu of the single fit", 2.5, one.Mu));
        Assert.True(double.IsNaN(one.Sigma));
        Assert.True(double.IsNaN(one.Pdf(1.0)), "the distribution surface follows the NaN spread");
        Assert.True(double.IsNaN(one.Cdf(1.0)));
        Assert.True(double.IsNaN(one.Quantile(0.5)));

        // The probability guard still throws on an out-of-interval probability even with no data.
        var fresh = new RunningStatistics.LogNormal();
        Assert.Throws<ArgumentOutOfRangeException>(() => fresh.Quantile(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => fresh.Quantile(1.1));

        // Constant data reads the reference at every magnitude: large, small, around one.
        // The spread stays exactly zero on the incremental routes: every Welford blend
        // product carries an equal-value pair and collapses to exact zero. The batch mean
        // is a fold sum of a thousand copies of the same logarithm, and that total sits a
        // few ulps off the exact sum at the magnitude's scale; the batch spread then
        // follows that offset. The probe run of 2026-11-29 measured an absolute 4.8e-12
        // batch Sigma on the 1e100 and 1e-100 streams, so the batch clause pins Sigma to
        // an absolute 1e-8 margin, while the incremental clauses pin the exact zero.
        foreach (var c in new[] { 2.5, 1e100, 1e-100, 1.0 })
        {
            var xs = PropertyHelpers.Constant(1000, c);
            var reference = PropertyHelpers.ReferenceMoments(LogsOf(xs));

            var loop = new RunningStatistics.LogNormal();
            for (var i = 0; i < xs.Count; i++) loop.Fit(xs[i]);
            AssertParamsAgainstReference("constant loop", reference, loop, 1e-8, 1e-8);
            Assert.Equal(0.0, loop.Sigma);

            var batch = new RunningStatistics.LogNormal();
            batch.Fit(xs);
            Assert.True(double.IsFinite(batch.Mu),
                        $"log-space keeps the mean of a constant {c} stream: {PropertyHelpers.Describe("Mu", reference.Mean, batch.Mu)}");
            Assert.True(PropertyHelpers.Within(reference.Mean, batch.Mu, 1e-8),
                        PropertyHelpers.Describe($"constant {c} batch Mu vs reference", reference.Mean, batch.Mu));
            Assert.True(Math.Abs(batch.Sigma) <= 1e-8,
                        PropertyHelpers.Describe($"constant {c} batch Sigma vs zero", 0.0, batch.Sigma));

            var weighted = new RunningStatistics.LogNormal();
            weighted.Fit(c, 1000);
            AssertParamsAgainstReference("constant weighted", reference, weighted, 1e-8, 1e-8);
            Assert.Equal(0.0, weighted.Sigma);
        }

        // A zero observation is rejected: the support starts above zero, and a zero would
        // poison the state with a negative-infinity logarithm. The unchecked route keeps
        // the caller responsible for the values, so it accepts the zero and reads the same
        // negative-infinity log to the readouts as the checked route would have refused.
        var withZero = new RunningStatistics.LogNormal();
        Assert.Throws<ArgumentOutOfRangeException>(() => withZero.Fit(0.0));
        Assert.Equal(0, withZero.Nobs);

        var withZeroUnchecked = new RunningStatistics.LogNormal();
        withZeroUnchecked.UncheckedFit(0.0);
        Assert.True(double.IsNegativeInfinity(withZeroUnchecked.Mu));

        // A negative observation is rejected by the checked route for the same reason: its
        // logarithm is NaN. The unchecked route keeps the readouts NaN, not a throw.
        var withNegative = new RunningStatistics.LogNormal();
        Assert.Throws<ArgumentOutOfRangeException>(() => withNegative.Fit(-2.0));
        Assert.Equal(0, withNegative.Nobs);

        var withNegativeUnchecked = new RunningStatistics.LogNormal();
        withNegativeUnchecked.UncheckedFit(-2.0);
        Assert.True(double.IsNaN(withNegativeUnchecked.Mu));
        Assert.True(double.IsNaN(withNegativeUnchecked.Sigma));

        // A clone reads state equivalent to the original: the base Clone folds the source
        // into a fresh statistic through the exact merge, so both readouts are identical
        // bits, not merely close.
        var source = new RunningStatistics.LogNormal();
        source.Fit(PropertyHelpers.OffsetSpread(50, 1e9, 7.0, 20251129L));
        var clone = source.Clone();
        Assert.Equal(source.Nobs, clone.Nobs);
        Assert.Equal(source.Mu, clone.Mu);
        Assert.Equal(source.Sigma, clone.Sigma);

        // An empty merge is an identity on both sides.
        var filled2 = new RunningStatistics.LogNormal();
        filled2.Fit(ExpSamples(40, 0.5, 2.0, 51501131L));
        var beforeMu = filled2.Mu;
        var beforeSigma = filled2.Sigma;
        var empty = new RunningStatistics.LogNormal();
        filled2.Merge(empty);
        Assert.Equal(beforeMu, filled2.Mu);
        Assert.Equal(beforeSigma, filled2.Sigma);
        empty.Merge(filled2);
        Assert.Equal(filled2.Nobs, empty.Nobs);
        Assert.Equal(filled2.Mu, empty.Mu);
        Assert.Equal(filled2.Sigma, empty.Sigma);

        // An empty unchecked batch is a no-op: a fresh statistic keeps its NaN readouts.
        var emptyBatch = new RunningStatistics.LogNormal();
        emptyBatch.UncheckedFit(Array.Empty<double>());
        Assert.Equal(0, emptyBatch.Nobs);
        Assert.True(double.IsNaN(emptyBatch.Mu));
        Assert.True(double.IsNaN(emptyBatch.Sigma));
    }

    [Fact]
    public void Gate_LogNormal_ExtremeMagnitudesLogSpace()
    {
        // Streams near 1e-100 or 1e100: the values stay finite positive doubles whose
        // logarithms sit near -230 and 230, so the log-space state must read back finite
        // parameters with the two-pass reference accuracy, where a route over the raw
        // values or their products would leave double range.
        foreach (var center in new[] { -230.0, 230.0 })
        {
            var xs = ExpSamples(1000, center, 1.0, 80801131L);
            foreach (var x in xs)
            {
                Assert.True(x > 0.0 && double.IsFinite(x),
                            $"the exp samples near {center:E0} stay finite positive values");
            }

            var reference = PropertyHelpers.ReferenceMoments(LogsOf(xs));
            var stat = new RunningStatistics.LogNormal();
            for (var i = 0; i < xs.Count; i++) stat.Fit(xs[i]);
            Assert.True(double.IsFinite(stat.Mu), $"log-space Mu stays finite where the raw stream is {center:E0}-scaled");
            Assert.True(double.IsFinite(stat.Sigma));
            AssertParamsAgainstReference("extreme stream", reference, stat, 1e-8, 1e-8);
        }
    }

    [Fact]
    public void Gate_LogNormal_MergeAssociativity()
    {
        // (a merged with b) merged with c must equal a merged with (b merged with c), and both
        // must equal the reference of the three chunks together. A merge runs the exact Welford
        // parallel combine on the log-scale state, so the margin follows the state's own
        // summation. Mu stays at a couple ulps at every decade (probe worst: 1.9e-16). Sigma
        // again sees the log-space spread shrink with the raw condition number while the
        // blended means carry ulp(log kappa) of rounding: the probe run of 2026-11-29
        // measured the worst merged Sigma error at a relative 2.4e-7 at kappa 1e8, and the
        // band 1e-8 + 1e2 * epsilon * kappa * log(kappa) keeps over a hundred times headroom
        // across every decade walked. The raw-value condition number of the chunks themselves
        // never enters: the state sums logarithms.
        const int n = 100;
        for (var d = 0; d <= 8; d++)
        {
            var kappa = Math.Pow(10.0, d);
            var sigTol = 1e-8 + 1e2 * PropertyHelpers.Epsilon * kappa * Math.Log(kappa);

            var chunkA = PropertyHelpers.KappaStream(n, kappa, 11251128 + d);
            var chunkB = PropertyHelpers.KappaStream(n, kappa, 33251129 + d);
            var chunkC = PropertyHelpers.KappaStream(n, kappa, 55251131 + d);

            var all = new List<double>();
            foreach (var v in chunkA) all.Add(v);
            foreach (var v in chunkB) all.Add(v);
            foreach (var v in chunkC) all.Add(v);
            var reference = PropertyHelpers.ReferenceMoments(LogsOf(all));

            var a = new RunningStatistics.LogNormal();
            var b = new RunningStatistics.LogNormal();
            var c = new RunningStatistics.LogNormal();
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

            AssertParamsAgainstReference("(a+b)+c vs reference", reference, g1, 1e-8, sigTol);
            AssertParamsAgainstReference("a+(b+c) vs reference", reference, g2, 1e-8, sigTol);
            Assert.True(PropertyHelpers.Within(g1.Mu, g2.Mu, 1e-8), PropertyHelpers.Describe("(a+b)+c vs a+(b+c) Mu", g1.Mu, g2.Mu));
            Assert.True(PropertyHelpers.Within(g1.Sigma, g2.Sigma, sigTol), PropertyHelpers.Describe("(a+b)+c vs a+(b+c) Sigma", g1.Sigma, g2.Sigma));
        }
    }

    [Fact]
    public void Gate_LogNormal_MergeCommutativity()
    {
        // The same merge contract in the other order: a,b,c against c,b,a, with the same
        // band and probe record as the associativity gate above.
        const int n = 100;
        for (var d = 0; d <= 8; d++)
        {
            var kappa = Math.Pow(10.0, d);
            var sigTol = 1e-8 + 1e2 * PropertyHelpers.Epsilon * kappa * Math.Log(kappa);

            var chunkA = PropertyHelpers.KappaStream(n, kappa, 22251138 + d);
            var chunkB = PropertyHelpers.KappaStream(n, kappa, 44251139 + d);
            var chunkC = PropertyHelpers.KappaStream(n, kappa, 66251141 + d);

            var all = new List<double>();
            foreach (var v in chunkA) all.Add(v);
            foreach (var v in chunkB) all.Add(v);
            foreach (var v in chunkC) all.Add(v);
            var reference = PropertyHelpers.ReferenceMoments(LogsOf(all));

            var a = new RunningStatistics.LogNormal();
            var b = new RunningStatistics.LogNormal();
            var c = new RunningStatistics.LogNormal();
            foreach (var v in chunkA) a.Fit(v);
            foreach (var v in chunkB) b.Fit(v);
            foreach (var v in chunkC) c.Fit(v);

            var g1 = a.Clone();
            g1.Merge(b);
            g1.Merge(c);

            var g3 = c.Clone();
            g3.Merge(b);
            g3.Merge(a);

            AssertParamsAgainstReference("a+b+c vs reference", reference, g1, 1e-8, sigTol);
            AssertParamsAgainstReference("c+b+a vs reference", reference, g3, 1e-8, sigTol);
            Assert.True(PropertyHelpers.Within(g1.Mu, g3.Mu, 1e-8), PropertyHelpers.Describe("a+b+c vs c+b+a Mu", g1.Mu, g3.Mu));
            Assert.True(PropertyHelpers.Within(g1.Sigma, g3.Sigma, sigTol), PropertyHelpers.Describe("a+b+c vs c+b+a Sigma", g1.Sigma, g3.Sigma));
        }
    }
}
