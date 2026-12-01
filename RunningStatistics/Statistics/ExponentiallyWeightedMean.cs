using System;

namespace RunningStatistics;

/// <summary>
/// An exponentially weighted mean: a running average that gives each new observation a fixed
/// weight and lets the older state keep the rest. The readout normalizes the weights, so a
/// constant stream reads that constant and a lone observation reads itself.
/// </summary>
/// <remarks>
/// <see cref="Alpha"/> never changes. A weighted fit equals that many single fits, and
/// <see cref="Merge"/> of two statistics with the same alpha reads the average of this
/// stream followed by the other's. The merge is order-dependent because the streams are
/// concatenated.
///
/// <see cref="Merge"/> requires both statistics to share one alpha and throws otherwise.
/// <see cref="InexactMerge"/> replays the other statistic's value and count through this
/// statistic's fold for a different alpha.
/// </remarks>
public sealed class ExponentiallyWeightedMean : RunningStatisticBase<double, ExponentiallyWeightedMean>
{
    private long _nobs;
    private double _value;
    private double _mass;
    private readonly double _alpha;

    /// <summary>
    /// Creates an exponentially weighted mean.
    /// </summary>
    /// <param name="alpha">The smoothing factor, in the open interval (0, 1). Each
    /// observation takes weight <paramref name="alpha"/> against the older state. A larger
    /// alpha reacts faster; a smaller alpha smooths more.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="alpha"/>
    /// is not a number in the open interval (0, 1).</exception>
    public ExponentiallyWeightedMean(double alpha = 0.1)
    {
        if (alpha is not (> 0.0 and < 1.0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(alpha), alpha, "The smoothing factor must be in the open interval (0, 1).");
        }

        _alpha = alpha;
    }

    /// <summary>
    /// Gets the smoothing factor: every observation's weight against the older state.
    /// </summary>
    public double Alpha => _alpha;

    /// <summary>
    /// Gets the exponentially weighted average, or <see cref="double.NaN"/> when
    /// nothing has been fitted yet. The readout never throws for too few
    /// observations.
    /// </summary>
    public double Value => _nobs == 0 ? double.NaN : _value;

    /// <inheritdoc/>
    public override long Nobs => _nobs;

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
    /// A batch of equal observations folds in one step: after <paramref name="count"/> steps
    /// the older state keeps weight (1 − alpha)^count and the batch takes the rest.
    /// </remarks>
    public override void UncheckedFit(double value, long count)
    {
        if (count == 0) return;

        // One fit skips the power: one step decays the state by exactly
        // (1 − alpha) and takes alpha, the documented update rule itself.
        var decay = count == 1 ? 1.0 - _alpha : Math.Pow(1.0 - _alpha, (double)count);
        var batch = count == 1 ? _alpha : 1.0 - decay;
        checked { _nobs += count; }
        if (_mass == 0)
        {
            _value = value;
            _mass = batch;
            return;
        }

        var oldMass = _mass;
        _mass = decay * oldMass + batch;
        _value = (decay * oldMass * _value + batch * value) / _mass;
    }

    public override void Reset()
    {
        _nobs = 0;
        _value = 0;
        _mass = 0;
    }

    public override ExponentiallyWeightedMean CloneEmpty() => new(_alpha);

    /// <summary>
    /// Merges another exponentially weighted mean into this one.
    /// </summary>
    /// <param name="exponentiallyWeightedMean">The other statistic to merge in. It
    /// must share this statistic's smoothing factor.</param>
    /// <remarks>
    /// With the same alpha the merge is exact: the result reads the weighted average of this
    /// statistic's observations followed by the other's.
    ///
    /// With a different alpha the merge throws and leaves this statistic unchanged. Use
    /// <see cref="InexactMerge"/> for that case.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when the other statistic has a
    /// different smoothing factor. This statistic keeps its state when the merge
    /// throws.</exception>
    public override void Merge(ExponentiallyWeightedMean exponentiallyWeightedMean)
    {
        // The shape check runs before any state is touched, so a rejected merge
        // leaves this statistic exactly as it was.
        if (_alpha != exponentiallyWeightedMean._alpha)
        {
            throw new ArgumentException(
                "The two ExponentiallyWeightedMean objects must share one smoothing factor. " +
                $"Got {Alpha} and {exponentiallyWeightedMean.Alpha}. Use InexactMerge to combine different factors.",
                nameof(exponentiallyWeightedMean));
        }

        if (exponentiallyWeightedMean._nobs == 0) return;

        // A fresh receiver takes the other's state whole: the concatenation of
        // nothing and the other's stream is the other's stream.
        if (_nobs == 0)
        {
            _value = exponentiallyWeightedMean._value;
            _mass = exponentiallyWeightedMean._mass;
            _nobs = exponentiallyWeightedMean._nobs;
            return;
        }

        checked { _nobs += exponentiallyWeightedMean._nobs; }

        // The receiver's mass shifts by the other's count: its whole weight run
        // gains one more factor of (1 - alpha) per observation the other fitted.
        var decay = Math.Pow(1.0 - _alpha, (double)exponentiallyWeightedMean._nobs);
        var newMass = decay * _mass + exponentiallyWeightedMean._mass;
        _value = (decay * _mass * _value + exponentiallyWeightedMean._mass * exponentiallyWeightedMean._value) / newMass;
        _mass = newMass;
    }

    /// <summary>
    /// Merges another exponentially weighted mean into this one, replaying the other's
    /// value and count through this statistic's fold when the smoothing factors differ.
    /// </summary>
    /// <param name="exponentiallyWeightedMean">The other statistic to merge in. It
    /// may carry any smoothing factor.</param>
    /// <remarks>
    /// Same alpha: this method merges exactly like <see cref="Merge"/>.
    ///
    /// Different alphas: the other's weighted value is replayed as a weighted fit. The
    /// counts stay exact. The other's history is approximate, because one average stands in
    /// for that whole run of observations.
    /// </remarks>
    public void InexactMerge(ExponentiallyWeightedMean exponentiallyWeightedMean)
    {
        if (_alpha == exponentiallyWeightedMean._alpha)
        {
            Merge(exponentiallyWeightedMean);
            return;
        }

        if (exponentiallyWeightedMean._nobs == 0) return;
        UncheckedFit(exponentiallyWeightedMean._value, exponentiallyWeightedMean._nobs);
    }

    public override string ToString() => base.ToString() + $" | Alpha={Alpha}, Value={Value}";
}
