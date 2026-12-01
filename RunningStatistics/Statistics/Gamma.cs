using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// Fits a gamma distribution to a stream of positive observations and reports its
/// maximum-likelihood shape and scale.
/// </summary>
/// <remarks>
/// Values at or below zero are not rejected. A zero in the stream gives a shape of 0 and an
/// infinite scale. A negative observation makes the readouts NaN. A constant stream gives
/// positive infinite shape and zero scale. Only NaN and infinite observations are rejected.
///
/// Fewer than two observations leave the fit undefined, and the shape and scale read NaN.
/// </remarks>
public sealed class Gamma : RunningStatisticBase<double, Gamma>
{
    private long _nobs, _stateKey, _solvedKey;
    private double _sum, _sumCorrection, _logSum, _logCorrection;
    private double _alpha, _theta;


    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the arithmetic mean of the observations.
    /// </summary>
    public double Mean => Nobs < 1 ? double.NaN : (_sum + _sumCorrection) / Nobs;

    /// <summary>
    /// Gets the maximum-likelihood shape of the fitted gamma distribution, or
    /// <see cref="double.NaN"/> when fewer than two observations have been fitted.
    /// </summary>
    /// <remarks>
    /// A constant stream reads positive infinity. A stream holding a zero reads zero.
    /// </remarks>
    public double Alpha
    {
        get
        {
            if (Nobs < 2) return double.NaN;
            EnsureSolved();
            return _alpha;
        }
    }

    /// <summary>
    /// Gets the maximum-likelihood scale of the fitted gamma distribution, or
    /// <see cref="double.NaN"/> when fewer than two observations have been fitted.
    /// </summary>
    public double Theta
    {
        get
        {
            if (Nobs < 2) return double.NaN;
            EnsureSolved();
            return _theta;
        }
    }


    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is NaN or infinity.
    /// </exception>
    public override void Fit(double value)
    {
        Require.Finite(value);
        UncheckedFit(value, 1);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(double value)
    {
        UncheckedFit(value, 1);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is NaN or infinity.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="count"/> is negative.
    /// </exception>
    public override void Fit(double value, long count)
    {
        Require.Finite(value);
        Require.NonNegative(count);
        if (count == 0) return;
        UncheckedFit(value, count);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Fitting a value with a count gives the same readouts as fitting the value that many
    /// times.
    /// </remarks>
    public override void UncheckedFit(double value, long count)
    {
        // A zero count is no observation, so no logarithm is taken. Without this guard
        // a zero value would fold 0 * log(0), which is NaN, into the logarithm sum.
        if (count == 0) return;

        checked { _nobs += count; }
        Touch();
        Accumulate(value * count);
        AccumulateLogarithm(Math.Log(value) * count);
    }

    /// <summary>
    /// Adds one term to the sum with its compensation.
    /// </summary>
    private void Accumulate(double term)
    {
        var t = _sum + term;
        // A saturated total would send infinities through the two-sum below and turn the
        // mean into NaN, so the collection step is skipped there and the infinity stays,
        // the way the plain fold summed it before.
        if (Math.Abs(t) < double.PositiveInfinity)
        {
            // Knuth two-sum: these six operations return exactly the bits that the
            // rounded addition above lost.
            var bvirt = t - _sum;
            var aver = t - bvirt;
            _sumCorrection += (_sum - aver) + (term - bvirt);
        }

        _sum = t;
    }

    /// <summary>
    /// Adds one term to the logarithm sum with its compensation.
    /// </summary>
    private void AccumulateLogarithm(double term)
    {
        var t = _logSum + term;
        if (Math.Abs(t) < double.PositiveInfinity)
        {
            var bvirt = t - _logSum;
            var aver = t - bvirt;
            _logCorrection += (_logSum - aver) + (term - bvirt);
        }

        _logSum = t;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The observations are read in one pass. The whole batch is checked before any of it is
    /// added, so a rejected observation leaves the statistic exactly as it was.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="values"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when one of the observations in the collection is NaN or infinity.
    /// </exception>
    public override void Fit(IEnumerable<double> values)
    {
        Require.NotNull(values, nameof(values));

        var sumTotal = 0.0;
        var sumCorrection = 0.0;
        var logTotal = 0.0;
        var logCorrection = 0.0;
        var count = 0L;

        foreach (var x in values)
        {
            Require.Finite(x);
            var logTerm = Math.Log(x);

            var t = sumTotal + x;
            if (Math.Abs(t) < double.PositiveInfinity)
            {
                var bvirt = t - sumTotal;
                var aver = t - bvirt;
                sumCorrection += (sumTotal - aver) + (x - bvirt);
            }

            sumTotal = t;

            var lt = logTotal + logTerm;
            if (Math.Abs(lt) < double.PositiveInfinity)
            {
                var bvirt = lt - logTotal;
                var aver = lt - bvirt;
                logCorrection += (logTotal - aver) + (logTerm - bvirt);
            }

            logTotal = lt;
            count++;
        }

        if (count == 0) return;

        checked { _nobs += count; }

        // The batch commits in one step: each local total folds into its running pair
        // the way a merge does, so the state stays exactly as it was when an
        // observation was rejected before the commit.
        Touch();
        Accumulate(sumTotal);
        _sumCorrection += sumCorrection;
        AccumulateLogarithm(logTotal);
        _logCorrection += logCorrection;
    }

    /// <inheritdoc/>
    public override void UncheckedFit(IEnumerable<double> values)
    {
        // The unchecked twin of the fold above: the caller vouches for the values, so
        // only the per-observation checks are skipped. The corrections beside the two
        // totals have to stay, or a canceling batch reads back wrong sums.
        var sumTotal = 0.0;
        var sumCorrection = 0.0;
        var logTotal = 0.0;
        var logCorrection = 0.0;
        var count = 0L;
        foreach (var x in values)
        {
            var logTerm = Math.Log(x);

            var t = sumTotal + x;
            if (Math.Abs(t) < double.PositiveInfinity)
            {
                var bvirt = t - sumTotal;
                var aver = t - bvirt;
                sumCorrection += (sumTotal - aver) + (x - bvirt);
            }

            sumTotal = t;

            var lt = logTotal + logTerm;
            if (Math.Abs(lt) < double.PositiveInfinity)
            {
                var bvirt = lt - logTotal;
                var aver = lt - bvirt;
                logCorrection += (logTotal - aver) + (logTerm - bvirt);
            }

            logTotal = lt;
            count++;
        }

        if (count == 0) return;
        checked { _nobs += count; }
        Touch();
        Accumulate(sumTotal);
        _sumCorrection += sumCorrection;
        AccumulateLogarithm(logTotal);
        _logCorrection += logCorrection;
    }

    public override void Reset()
    {
        _nobs = 0;
        _sum = 0;
        _sumCorrection = 0;
        _logSum = 0;
        _logCorrection = 0;
        _stateKey = 0;
        // The cache keys must agree after a reset, or a later fit that brings the state
        // key back to the old solved key would read the shape of the discarded stream.
        _solvedKey = 0;
        _alpha = 0;
        _theta = 0;
    }

    public override Gamma CloneEmpty() => new();

    /// <remarks>
    /// Merging two statistics gives the same fit as fitting the combined stream.
    /// </remarks>
    public override void Merge(Gamma other)
    {
        if (other.Nobs == 0) return;
        checked { _nobs += other.Nobs; }
        Touch();
        Accumulate(other._sum);
        _sumCorrection += other._sumCorrection;
        AccumulateLogarithm(other._logSum);
        _logCorrection += other._logCorrection;
    }

    /// <summary>
    /// Marks the state as changed, so the next read solves the shape and scale again.
    /// </summary>
    private void Touch()
    {
        _stateKey++;
    }

    /// <summary>
    /// Reads the cached shape and scale, solving them first if the state changed since the
    /// last solve.
    /// </summary>
    private void EnsureSolved()
    {
        if (_solvedKey == _stateKey) return;

        var mean = (_sum + _sumCorrection) / Nobs;
        var meanLog = (_logSum + _logCorrection) / Nobs;
        var s = Math.Log(mean) - meanLog;

        _alpha = ShapeFromGap(s);
        _theta = mean / _alpha;
        _solvedKey = _stateKey;
    }

    /// <summary>
    /// Solves <c>log(a) - psi(a) = s</c> for the shape.
    /// </summary>
    /// <param name="s">The Jensen gap ratio of the state.</param>
    /// <returns>The shape whose Jensen gap is the ratio.</returns>
    /// <remarks>
    /// A ratio at or below zero is a constant stream and gives an infinite shape. A ratio of
    /// positive infinity is a stream holding a zero and gives a zero shape.
    /// </remarks>
    private static double ShapeFromGap(double s)
    {
        if (double.IsNaN(s)) return double.NaN;
        if (s <= 0.0) return double.PositiveInfinity;
        if (double.IsPositiveInfinity(s)) return 0.0;

        var lo = 1.0;
        var hi = 1.0;
        var gapAtOne = -SpecialFunctions.Digamma(1.0);
        if (gapAtOne == s) return 1.0;

        if (gapAtOne > s)
        {
            // The gap decreases with the shape, so a gap above the ratio at one means
            // the root sits above one: grow the upper bound until the gap passes it.
            while (JensenGap(hi) > s)
            {
                lo = hi;
                hi *= 2.0;
            }
        }
        else
        {
            while (JensenGap(lo) < s)
            {
                hi = lo;
                lo *= 0.5;
            }
        }

        return RootFinding.FindRoot(
            a => JensenGap(a) - s,
            lowerBound: lo,
            upperBound: hi,
            accuracy: Precision.DoublePrecision,
            maxIterations: 100);
    }

    /// <summary>
    /// Gets the Jensen gap <c>log(a) - psi(a)</c> of a gamma shape.
    /// </summary>
    /// <param name="a">The shape.</param>
    /// <returns>The gap of the shape.</returns>
    private static double JensenGap(double a) => Math.Log(a) - SpecialFunctions.Digamma(a);

    /// <summary>
    /// Gets the probability density of the fitted distribution at a point.
    /// </summary>
    /// <param name="x">Where to evaluate.</param>
    /// <remarks>
    /// Below the support the density is zero. A degenerate fit reads a spike at its mass. A
    /// fit with a negative observation reads NaN everywhere.
    /// </remarks>
    public double Pdf(double x)
    {
        var alpha = Alpha;
        var theta = Theta;
        if (double.IsNaN(alpha) || double.IsNaN(theta) || double.IsNaN(x)) return double.NaN;

        if (alpha == 0.0 || theta == 0.0)
        {
            var at = alpha == 0.0 ? 0.0 : Mean;
            return x == at ? double.PositiveInfinity : 0.0;
        }

        if (x < 0.0) return 0.0;
        if (x == 0.0)
        {
            return alpha < 1.0 ? double.PositiveInfinity : alpha == 1.0 ? 1.0 / theta : 0.0;
        }

        if (double.IsPositiveInfinity(x)) return 0.0;

        var z = x / theta;
        return Math.Exp((alpha - 1.0) * Math.Log(z) - z - SpecialFunctions.GammaLn(alpha)) / theta;
    }

    /// <summary>
    /// Gets the probability that an observation of the fitted distribution is at or below a
    /// point.
    /// </summary>
    /// <param name="x">Where to evaluate.</param>
    /// <remarks>
    /// Below the support the probability is zero. A degenerate fit reads the step function of
    /// its point mass.
    /// </remarks>
    public double Cdf(double x)
    {
        var alpha = Alpha;
        var theta = Theta;
        if (double.IsNaN(alpha) || double.IsNaN(theta) || double.IsNaN(x)) return double.NaN;

        if (alpha == 0.0) return x > 0.0 ? 1.0 : 0.0;
        if (theta == 0.0) return x < Mean ? 0.0 : 1.0;
        if (x <= 0.0) return 0.0;

        var p = SpecialFunctions.UnsafeGammaRegularized(alpha, x / theta);
        return Math.Max(0.0, Math.Min(1.0, p));
    }

    /// <summary>
    /// Gets the value below which the given fraction of the fitted distribution lies.
    /// </summary>
    /// <param name="p">The probability to invert.</param>
    /// <remarks>
    /// The endpoints of the probability read the endpoints of the support. A degenerate fit
    /// reads its mass.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="p"/> is not in the interval [0, 1].
    /// </exception>
    public double Quantile(double p)
    {
        Require.ValidProbability(p);
        var alpha = Alpha;
        var theta = Theta;
        if (double.IsNaN(alpha) || double.IsNaN(theta)) return double.NaN;
        if (p == 0.0) return 0.0;
        if (p == 1.0) return double.PositiveInfinity;
        if (alpha == 0.0) return 0.0;
        if (theta == 0.0) return Mean;

        var hi = theta;
        while (Cdf(hi) < p)
        {
            hi *= 2.0;
            if (!double.IsFinite(hi)) return double.PositiveInfinity;
        }

        return RootFinding.FindRoot(
            x => Cdf(x) - p,
            lowerBound: 0.0,
            upperBound: hi,
            accuracy: 1e-12,
            maxIterations: 100);
    }

    public override string ToString() => base.ToString() + $" | α={Alpha}, θ={Theta}";
}
