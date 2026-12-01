using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// A running statistic for the two-parameter gamma distribution: it fits the positive
/// observations of a stream and reports the maximum-likelihood shape and scale of a
/// Gamma(alpha, theta) distribution for that stream.
/// </summary>
/// <remarks>
/// The state is the count of observations, their running sum, and a compensated running
/// sum of their logarithms. The likelihood equations for a gamma fit reduce to one
/// equation in the shape: the ratio
/// <c>log(mean) - mean(log)</c> of the two readouts equals the Jensen gap
/// <c>log(alpha) - psi(alpha)</c>, where <c>psi</c> is the digamma function
/// <see cref="SpecialFunctions.Digamma"/> of the shape. That ratio never touches the
/// observations again once the state holds the sums, so a fit costs one logarithm per
/// observation and one root-find per solved shape, done once and cached until the state
/// changes. The scale follows from the mean: <c>theta = mean / alpha</c>. Because the
/// ratio is invariant under multiplying every observation by a constant, the shape is
/// too: scaling a stream scales the scale and leaves the shape alone.
///
/// The statistic fits a positive-valued stream. It does not reject values at or below
/// zero, mirroring <see cref="GeometricMean"/>: <c>Math.Log(0.0)</c> is negative
/// infinity, so the ratio becomes positive infinity, and the readouts report the limit
/// of the MLE it implies — shape <c>0</c>, scale <see cref="double.PositiveInfinity"/>.
/// A negative observation carries the <c>NaN</c> of its logarithm into the ratio, and
/// the readouts become NaN. A constant stream makes the ratio vanish: the MLE there
/// degenerates to shape positive infinity and scale zero, a point mass at the mean.
/// Only NaN and infinite observations are rejected by <c>Fit</c>, the same validation
/// every other numeric statistic applies.
///
/// <c>Nobs</c> below two leaves the shape unsolved: a single observation is a location,
/// not a spread, and <c>Alpha</c> and <c>Theta</c> read NaN there.
/// </remarks>
public sealed class Gamma : RunningStatisticBase<double, Gamma>
{
    private long _nobs, _stateKey, _solvedKey;
    private double _sum, _sumCorrection, _logSum, _logCorrection;
    private double _alpha, _theta;


    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the arithmetic mean of the observations, the center of the state.
    /// </summary>
    public double Mean => Nobs < 1 ? double.NaN : (_sum + _sumCorrection) / Nobs;

    /// <summary>
    /// Gets the maximum-likelihood shape of the fitted gamma distribution, or
    /// <see cref="double.NaN"/> when fewer than two observations have been fitted.
    /// </summary>
    /// <remarks>
    /// The shape solves <c>log(a) - psi(a) = log(mean) - mean(log)</c>. The solve is
    /// cached: it reruns only when the count or either sum has changed since the last
    /// read. A constant stream solves to positive infinity; a stream holding a zero
    /// solves to zero, the limits of the ratio its sums carry.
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
    /// The weighted observation enters twice: <c>value * count</c> into the sum and
    /// <c>log(value) * count</c> into the logarithm sum. That pair is exactly what
    /// <c>count</c> single fits of the value accumulate, so the readouts cannot tell
    /// the two routes apart.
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
    /// Adds one term to the logarithm sum with its compensation, the same fold
    /// <see cref="GeometricMean"/> keeps beside its logarithm total.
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
    /// The fold runs in one pass over the collection, with no list and no buffer, so a
    /// one-shot generator works and a collection larger than memory works. Both sums
    /// keep their correction beside their total, so a batch whose logarithms cancel
    /// keeps the small ones a plain fold would drop. Each observation is checked
    /// before its terms are folded, and the state is committed only after the whole
    /// batch has passed validation, so a rejected observation stops the read and
    /// leaves the statistic exactly as it was.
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
    /// Merging is exact at the state level: counts add, the two sums add, and each
    /// correction travels with its total. That is the same pair of rules a split
    /// stream obeys, so a merge reads the fit of the whole stream, not a weighted
    /// blend of two readouts.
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
    /// Marks the state changed: the cached shape and scale no longer describe it, and
    /// the next read solves them again. Every state mutation calls this, so the
    /// getters stay cheap between the mutations instead of re-solving per read.
    /// </summary>
    private void Touch()
    {
        _stateKey++;
    }

    /// <summary>
    /// Reads the cached shape and scale, solving them first if the state has changed
    /// since the last solve.
    /// </summary>
    /// <remarks>
    /// The solve target is the Jensen-gap ratio of the two sums. Its two
    /// degenerate values carry the documented conventions: a ratio at or below zero,
    /// which is what a constant stream leaves once rounding has erased the gap,
    /// solves to an infinite shape and a zero scale; a ratio of positive infinity,
    /// which is what a zero in the stream leaves through the negative infinity of
    /// its logarithm, solves to a zero shape and an infinite scale.
    /// </remarks>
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
    /// Solves the likelihood equation <c>log(a) - psi(a) = s</c> for the shape.
    /// </summary>
    /// <param name="s">The Jensen-gap ratio of the state.</param>
    /// <returns>The shape whose Jensen gap is the ratio.</returns>
    /// <remarks>
    /// The gap <c>log(a) - psi(a)</c> maps positive shapes decreasingly onto the
    /// positive ratios, so the root is bracketed by doubling from one and taken to
    /// double precision by <c>RootFinding</c>. A ratio at or below zero is a
    /// constant stream, solved to an infinite shape; a ratio of positive infinity is
    /// a stream holding a zero, solved to a zero shape.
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
    /// The Jensen gap <c>log(a) - psi(a)</c> of a gamma shape: the difference between
    /// the logarithm of the arithmetic mean and the mean of the logarithms that a
    /// Gamma(a, 1) stream shows in the limit.
    /// </summary>
    /// <param name="a">The shape.</param>
    /// <returns>The gap of the shape.</returns>
    private static double JensenGap(double a) => Math.Log(a) - SpecialFunctions.Digamma(a);

    /// <summary>
    /// Computes the probability density function of the fitted distribution: the
    /// density of a Gamma(alpha, theta) draw at the point.
    /// </summary>
    /// <param name="x">Where to evaluate.</param>
    /// <remarks>
    /// The density is <c>x^(alpha - 1) e^(-x/theta) / (theta^alpha Gamma(alpha))</c>,
    /// assembled in the logarithm so neither power leaves the double range by way of
    /// its factors. Below the support the density is zero. A degenerate fit, the
    /// point-mass conventions of the constant stream or the zero in a stream, reads
    /// a spike at its mass: positive infinity there, zero elsewhere. A fit with a
    /// negative observation reads NaN everywhere.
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
    /// Computes the cumulative distribution function of the fitted distribution: the
    /// probability that a Gamma(alpha, theta) draw falls at or below the point.
    /// </summary>
    /// <param name="x">Where to evaluate.</param>
    /// <remarks>
    /// The probability is the regularized lower incomplete gamma of the shape at the
    /// scaled point, <c>P(alpha, x / theta)</c>. Below the support the probability is
    /// zero. A degenerate fit reads the step function of its point mass: the constant
    /// stream steps at its mean, the stream holding a zero steps above zero.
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
    /// Computes the quantile function of the fitted distribution: the point whose
    /// cumulative probability is the given one.
    /// </summary>
    /// <param name="p">The probability to invert.</param>
    /// <remarks>
    /// The inverse of the cumulative probability is a monotone function of the point,
    /// so the quantile is that root: the bracket doubles up from the scale and the
    /// Brent method takes the root. The endpoints of the probability read the
    /// endpoints of the support. A degenerate fit reads its mass.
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
