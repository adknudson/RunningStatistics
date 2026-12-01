using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// The running geometric mean of the observations fitted so far.
/// </summary>
/// <remarks>
/// The state is the count of observations plus the running sum of their logarithms. The
/// readout exponentiates the average of the logarithms, <c>exp(logSum / Nobs)</c>, which is
/// the geometric mean. Because the product of the observations is never formed, a stream
/// whose product would overflow or underflow — hundreds of values near <c>1e300</c> or
/// <c>1e-300</c> — still reads back the mean the values suggest. A merge is exact: it adds
/// the two counts and the two logarithm sums together. The logarithm sum is kept with the
/// same compensated fold <see cref="Sum"/> uses, so a stream whose logarithms cancel keeps
/// the small terms a plain fold would drop.
///
/// This statistic fits observations of a positive-valued stream. It does not reject values
/// at or below zero; the readout reports what the logarithms decide instead.
/// <c>Math.Log(0.0)</c> is negative infinity, so a zero in the stream reads the geometric
/// mean as zero — its true value — and <c>Math.Log</c> of a negative value is NaN, so the
/// readout becomes NaN. Only NaN and infinite observations are rejected by <c>Fit</c>, the
/// same validation every other numeric statistic applies.
/// </remarks>
public sealed class GeometricMean : RunningStatisticBase<double, GeometricMean>
{
    private long _nobs;
    private double _logSum, _logCorrection;


    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the current geometric mean, or <see cref="double.NaN"/> if <c>Nobs == 0</c>.
    /// </summary>
    /// <remarks>
    /// The average of the logarithms never exceeds the largest logarithm, so as long as the
    /// observations are finite, the exponentiation stays in <c>double</c> range apart from a
    /// rounding margin at the very top of it, where the readout can report
    /// <see cref="double.PositiveInfinity"/>. A zero in the stream reads the mean as zero, a
    /// negative value reads it as NaN.
    /// </remarks>
    public double Value => Nobs < 1 ? double.NaN : Math.Exp((_logSum + _logCorrection) / Nobs);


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
    public override void UncheckedFit(double value, long count)
    {
        // A zero count is no observation, so the logarithm is not taken. Without this
        // guard a zero value would fold 0 * log(0), which is NaN, into the state.
        if (count == 0) return;
        checked { _nobs += count; }
        Accumulate(Math.Log(value) * count);
    }

    /// <summary>
    /// Adds one term to the logarithm sum with its compensation.
    /// </summary>
    private void Accumulate(double logTerm)
    {
        var t = _logSum + logTerm;
        // A saturated total would send infinities through the two-sum below and turn the
        // readout into NaN, so the collection step is skipped there and the infinity stays,
        // the way the plain fold summed it before.
        if (Math.Abs(t) < double.PositiveInfinity)
        {
            // Knuth two-sum: these six operations return exactly the bits that the rounded
            // addition above lost. The branch-free form matters on mixed-magnitude streams,
            // where the alternative that picks a formula by magnitude mispredicts often.
            var bvirt = t - _logSum;
            var aver = t - bvirt;
            _logCorrection += (_logSum - aver) + (logTerm - bvirt);
        }

        _logSum = t;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The fold runs in one pass over the collection, with no list and no buffer, so a one-shot
    /// generator works and a collection larger than memory works. The fold carries a correction
    /// beside its total of logarithms one observation at a time, so a batch of canceling
    /// logarithms keeps the ones a plain fold would drop once the running total's spacing
    /// exceeds them. Each observation is checked before its logarithm is folded, and the state
    /// is committed only after the whole batch has passed validation, so a rejected observation
    /// stops the read and leaves the statistic exactly as it was.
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

        var logTotal = 0.0;
        var logCorrection = 0.0;
        var count = 0L;

        foreach (var x in values)
        {
            Require.Finite(x);
            var logTerm = Math.Log(x);
            var t = logTotal + logTerm;
            if (Math.Abs(t) < double.PositiveInfinity)
            {
                var bvirt = t - logTotal;
                var aver = t - bvirt;
                logCorrection += (logTotal - aver) + (logTerm - bvirt);
            }

            logTotal = t;
            count++;
        }

        if (count == 0) return;

        checked { _nobs += count; }

        // The batch commits in one step: the local total folds into the running pair the same
        // way a merge does, so the state stays exactly as it was when an observation was
        // rejected before the commit.
        Accumulate(logTotal);
        _logCorrection += logCorrection;
    }

    /// <inheritdoc/>
    public override void UncheckedFit(IEnumerable<double> values)
    {
        // The same compensated fold for the unchecked route: skipping the per-observation
        // checks is the only difference, the caller vouches for the values. The correction
        // beside the total has to stay, or a batch of canceling logarithms reads back the
        // wrong geometric mean even when every argument was valid to begin with.
        var logTotal = 0.0;
        var logCorrection = 0.0;
        var count = 0L;
        foreach (var x in values)
        {
            var logTerm = Math.Log(x);
            var t = logTotal + logTerm;
            if (Math.Abs(t) < double.PositiveInfinity)
            {
                var bvirt = t - logTotal;
                var aver = t - bvirt;
                logCorrection += (logTotal - aver) + (logTerm - bvirt);
            }

            logTotal = t;
            count++;
        }

        if (count == 0) return;
        checked { _nobs += count; }
        Accumulate(logTotal);
        _logCorrection += logCorrection;
    }

    public override void Reset()
    {
        _nobs = 0;
        _logSum = 0;
        _logCorrection = 0;
    }

    public override GeometricMean CloneEmpty() => new();

    /// <remarks>
    /// Merging is exact at the state level: counts add, logarithm sums add. That is the same
    /// pair of rules a split stream obeys, so a merge reads the geometric mean of the whole
    /// stream, not a weighted blend of two readouts.
    /// </remarks>
    public override void Merge(GeometricMean other)
    {
        if (other.Nobs == 0) return;
        checked { _nobs += other.Nobs; }
        Accumulate(other._logSum);
        _logCorrection += other._logCorrection;
    }

    public override string ToString() => base.ToString() + $" | G={Value}";
}
