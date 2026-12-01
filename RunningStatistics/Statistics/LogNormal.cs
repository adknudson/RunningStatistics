using System;
using System.Collections.Generic;
using System.Linq;

namespace RunningStatistics;

/// <summary>
/// Represents a running statistic for a log-normal distribution. I.e., it keeps track of the mean and
/// variance of the observations' logarithms, the parameters of a fitted log-normal. The class returns
/// the variance as the unbiased sample variance.
/// </summary>
/// <remarks>
/// A value is log-normal when its natural logarithm is normally distributed, so the state is the
/// count of observations plus the Welford mean and variance of <c>Math.log(x)</c>. The readouts
/// <see cref="Mu"/> and <see cref="Sigma"/> carry those parameters in logarithm units, the way a
/// fitted <c>LogNormal(μ, σ)</c> is written. A merge is exact: it runs the Welford parallel combine
/// on that log-scale state, so a merge reads the parameters of the joined stream, not a blend of
/// two readouts.
///
/// This statistic fits observations of a positive-valued stream, so every checked route rejects
/// an observation it cannot represent: a value at or below zero, NaN, and an infinite value.
/// Zero and negative values are outside the support, and the readouts of a log-normal are defined
/// on the positive values only; the same is true of the fitted parameter the stream implies,
/// whose natural logarithm is finite. The same rule holds on every checked overload, the way
/// <c>Normal</c> validates its single value before the update runs.
///
/// The logarithms keep extreme magnitudes inside the state: a value near <c>1e-100</c> or
/// <c>1e100</c> has a logarithm near <c>-230</c> or <c>230</c>, so streams whose product could
/// never be represented still fit and read back the parameters the values suggest.
/// </remarks>
public sealed class LogNormal : RunningStatisticBase<double, LogNormal>
{
    private double _mean, _varianceMean, _variance;
    private long _nobs;


    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the log-scale mean of the fitted distribution: the mean of the observations'
    /// logarithms. The fitted stream's own mean is <c>exp(Mu + Sigma^2 / 2)</c>, not this number.
    /// </summary>
    public double Mu => Nobs < 1 ? double.NaN : _mean;

    /// <summary>
    /// Gets the log-scale standard deviation of the fitted distribution: the square root of the
    /// unbiased sample variance of the observations' logarithms.
    /// </summary>
    public double Sigma => Nobs < 2 ? double.NaN : Math.Sqrt(_variance * Utils.Bessel(Nobs));


    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="value"/> is not a finite positive number.
    /// </exception>
    public override void Fit(double value)
    {
        Require.Positive(value);

        UncheckedFit(value, 1);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(double value)
    {
        UncheckedFit(value, 1);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="value"/> is not a finite positive number, or when
    /// <paramref name="count"/> is negative.
    /// </exception>
    public override void Fit(double value, long count)
    {
        Require.Positive(value);
        Require.NonNegative(count);
        if (count == 0) return;
        UncheckedFit(value, count);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(double value, long count)
    {
        // The log is taken once, then the Welford update of Normal runs on the log value.
        // The unchecked route trusts the caller to hand it positive finite values: a zero reaches
        // the update as negative infinity and a negative value as NaN, the same readouts the
        // checked route's validation would have refused.
        checked { _nobs += count; }

        var mu = _varianceMean;
        var g = (double)count / Nobs;
        var x = Math.Log(value);

        _mean = Utils.Smooth(_mean, x, g);
        _varianceMean = Utils.Smooth(_varianceMean, x, g);
        _variance = Utils.Smooth(_variance, (x - _varianceMean) * (x - mu), g);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// This route copies the collection into a list, so it reads every observation before it
    /// checks any of them: a one-shot generator is consumed in full, and a collection larger
    /// than memory needs that memory. The list also maps the observations to their logarithms
    /// up front, which is what lets the batch fold below run on plain log values. Validation
    /// still comes before the state update, so a rejected observation throws and leaves the
    /// statistic exactly as it was.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="values"/> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when one of the observations in the collection is not a finite positive number.
    /// </exception>
    public override void Fit(IEnumerable<double> values)
    {
        Require.NotNull(values, nameof(values));

        var logs = values.ToList();
        if (logs.Count == 0) return;

        // Validate and map in one pass over the copy: the collection is already fully
        // read, so a rejected value still leaves the state alone, and each logarithm is
        // taken once.
        for (var i = 0; i < logs.Count; i++)
        {
            Require.Positive(logs[i]);
            logs[i] = Math.Log(logs[i]);
        }

        UncheckedFit(logs);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(IEnumerable<double> values)
    {
        // The unchecked twin: the caller vouches for the values, so the batch goes straight
        // into the compensated fold without the validation pass.
        UncheckedFit(ToLogs(values));
    }

    // Each blend uses its own batch result on the log values. The exposed mean blends with
    // the compensated batch average. The variance route blends with the plain batch average
    // and the population variance. The update also adds the mean-shift term delta * delta
    // * g * (1 - g).
    private void UncheckedFit(List<double> logs)
    {
        // An empty batch is no observation. Without this guard the divisions below take
        // 0 / 0 and turn a fresh statistic's parameters into NaN.
        if (logs.Count == 0) return;

        checked { _nobs += logs.Count; }

        // One traversal carries both averages. Its running total is the plain fold, and the
        // correction held beside that total is what makes the other one compensated, so the
        // two folds share the total instead of walking the batch twice.
        var total = 0.0;
        var correction = 0.0;
        foreach (var x in logs)
        {
            var t = total + x;
            // A saturated total would send infinities through the two-sum below and turn the
            // batch average into NaN, so the collection step is skipped there and the
            // infinity stays, the way the plain fold averaged it before.
            if (Math.Abs(t) < double.PositiveInfinity)
            {
                // Knuth two-sum: these six operations return exactly the bits that the
                // rounded addition above lost. The branch-free form matters on mixed-magnitude
                // batches, where picking a formula by magnitude mispredicts often.
                var bvirt = t - total;
                var aver = t - bvirt;
                correction += (total - aver) + (x - bvirt);
            }

            total = t;
        }

        var mean = total / logs.Count;
        var blended = (total + correction) / logs.Count;
        var variance = ComputeVariance(logs, mean);
        var g = (double)logs.Count / Nobs;
        var delta = _varianceMean - mean;

        _mean = Utils.Smooth(_mean, blended, g);
        _varianceMean = Utils.Smooth(_varianceMean, mean, g);
        _variance = Utils.Smooth(_variance, variance, g) + delta * delta * g * (1 - g);
    }

    // The logarithms are built once here so the fold and the variance walk share them: the
    // mapped list is the batch's own storage, and the checks the public routes apply were
    // applied to the observations, not to these values.
    private static List<double> ToLogs(IEnumerable<double> values)
    {
        var logs = new List<double>();
        foreach (var x in values)
        {
            logs.Add(Math.Log(x));
        }

        return logs;
    }

    // The method returns the population variance of the batch of logarithms. The mean
    // argument is the plain batch average. This matches the batch variance path of
    // the Normal class. The fold is written out because the LINQ form drives a delegate once per
    // observation, about seven times the cost of the arithmetic below.
    private static double ComputeVariance(List<double> xs, double mean)
    {
        var total = 0.0;
        var n = xs.Count;
        for (var i = 0; i < n; i++)
        {
            var d = xs[i] - mean;
            total += d * d;
        }

        return total / n;
    }

    public override void Reset()
    {
        _nobs = 0;
        _mean = 0;
        _varianceMean = 0;
        _variance = 0;
    }

    public override LogNormal CloneEmpty() => new();

    // One count update and one blend weight drive both routes. A merged
    // count of zero means the receiver and the source are both empty.
    // The class then keeps the zero state of a new statistic.
    public override void Merge(LogNormal logNormal)
    {
        checked { _nobs += logNormal.Nobs; }
        if (Nobs == 0)
        {
            _mean = 0;
            return;
        }

        var g = (double)logNormal.Nobs / Nobs;
        var delta = _varianceMean - logNormal._varianceMean;

        _mean = Utils.Smooth(_mean, logNormal._mean, g);
        _varianceMean = Utils.Smooth(_varianceMean, logNormal._varianceMean, g);
        _variance = Utils.Smooth(_variance, logNormal._variance, g) + delta * delta * g * (1 - g);
    }

    /// <summary>
    /// Computes the probability density function (PDF) for a given value.
    /// </summary>
    /// <remarks>
    /// The density lives on the positive values only: the logarithm of a value at or below
    /// zero is negative infinity or NaN, so <c>Pdf</c> reads NaN there rather than zero.
    /// Below two observations the fitted spread is not a number, and the readout follows it.
    /// </remarks>
    public double Pdf(double x)
    {
        // Read the two parameters once each: the getters carry a virtual count check
        // and a square root, and both uses here want the same values.
        var s = Sigma;
        var d = (Math.Log(x) - Mu) / s;
        return Math.Exp(-0.5 * d * d) / (x * Constants.Sqrt2Pi * s);
    }

    /// <summary>
    /// Computes the cumulative distribution function (CDF) for a given value.
    /// </summary>
    /// <remarks>
    /// A value of zero has logarithm negative infinity, so <c>Cdf(0)</c> reads zero, the
    /// probability mass below the support's edge; a negative value reads NaN through its
    /// logarithm. The mass above the support's far edge comes out of the same rule:
    /// <c>Cdf(+infinity)</c> reads one.
    /// </remarks>
    public double Cdf(double x)
    {
        return 0.5 * SpecialFunctions.Erfc((Mu - Math.Log(x)) / (Sigma * Constants.Sqrt2));
    }

    /// <summary>
    /// Computes the quantile function for a given probability.
    /// </summary>
    /// <remarks>
    /// The quantile inverts the CDF in the log scale and exponentiates once: the median of
    /// a fitted log-normal is <c>exp(Mu)</c>, and the endpoints read the support's edges,
    /// zero and positive infinity.
    /// </remarks>
    /// <param name="p">The probability to compute the quantile for.</param>
    /// <returns>The quantile value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">If <paramref name="p"/> is not
    /// in the interval [0, 1].</exception>
    public double Quantile(double p)
    {
        Require.ValidProbability(p);
        return Math.Exp(Mu - Sigma * Constants.Sqrt2 * SpecialFunctions.ErfcInv(2.0 * p));
    }

    public override string ToString() => base.ToString() + $" | μ={Mu}, σ={Sigma}";
}
