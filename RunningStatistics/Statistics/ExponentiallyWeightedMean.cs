using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// <para>
/// An exponentially weighted mean: a running average that folds every new observation
/// with a constant smoothing factor instead of a shrinking count. The newest
/// observation carries the most weight, each older one is worth a fixed multiple of
/// the next, and the readout normalizes the weights, so a constant stream reads that
/// constant and a lone observation reads itself.
/// </para>
/// <para>
/// The convention is the Julia alpha form. OnlineStats.jl and OnlineStatsBase.jl
/// carry no dedicated EWMA type in their current sources (checked through v1.7.2 /
/// v1.8.1 in November 2026); the reference for the fold is their weighting
/// mechanism: a <c>Mean</c> driven by a constant weight, whose <c>smooth</c> update
/// is <c>value = alpha·new + (1 − alpha)·old</c>, exactly this class's fold up to the
/// normalization below. Julia's constant-weight mean starts at zero and leaves the
/// early weights uncorrected, so a short stream reads a value pulled toward zero.
/// This class accumulates the same weights and divides by their total — the mass-
/// corrected form pandas calls <c>adjust = true</c>. That correction is what makes
/// the short-stream readouts and the merges exact, as the gate facts hold.
/// </para>
/// <para>
/// Conventions convert. The per-step decay factor is <c>1 − alpha</c>. A half-life
/// h — the number of observations that halve an observation's weight — converts as
/// <c>alpha = 1 − 2^(−1/h)</c>. A span s — the average age of the weights, pandas'
/// and statsmodels' parameter — converts as <c>alpha = 2/(s + 1)</c>.
/// </para>
/// </summary>
/// <remarks>
/// <para>
/// The guarantees that hold after every route — fit, weighted fit, batch, merge,
/// reset or clone: <see cref="Alpha"/> never changes; the readout is the weighted
/// average of the whole stream, with weights alpha, alpha·(1 − alpha), ... oldest,
/// normalized to sum to one; a weighted <see cref="Fit(double, long)"/> equals that
/// many single fits; and <see cref="Merge"/> of two statistics sharing one alpha
/// equals the exponentially weighted mean of the first's observations followed by
/// the second's, exactly. Nobs counts every observation on every route. Like every
/// weighted mean of a concatenation, the merge is order-dependent: this statistic
/// first, then the other, is the stream order.
/// </para>
/// <para>
/// <see cref="Merge"/> requires both statistics to share one alpha: the exact
/// combine leans on the decay, and two different decays cannot combine in the
/// state. An incompatible merge throws and leaves this statistic alone, the house
/// policy that an incompatible merge is an error, not a silent approximation. A
/// caller who wants to combine different alphas opts in with <see cref="InexactMerge"/>,
/// which replays the other statistic's value and observation count through this
/// statistic's own fold.
/// </para>
/// <para>
/// State is O(1): the value, the mass of the accumulated weights, and the count.
/// The mass correction costs one multiply-add per fold. It is why the early
/// observations of a growing stream still influence the readout the way their
/// weights say they should.
/// </para>
/// </remarks>
public sealed class ExponentiallyWeightedMean : RunningStatisticBase<double, ExponentiallyWeightedMean>
{
    private long _nobs;
    private double _value;
    private double _mass;
    private readonly double _alpha;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExponentiallyWeightedMean"/> class.
    /// </summary>
    /// <param name="alpha">The smoothing factor, in the open interval (0, 1). Each
    /// observation takes weight alpha against the older state; the rest stays with
    /// the state. Bigger alpha reacts faster, smaller alpha smooths more. The
    /// default 0.1 is a convenience; convert your half-life or span with the
    /// formulas in the class notes.</param>
    ///
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="alpha"/>
    /// is not a number in the open interval (0, 1). NaN fails the interval too.
    /// A factor of zero would freeze the readout at its first value; one of one
    /// would make it the latest observation, and both are caller errors.</exception>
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
    /// The closed form for a batch of equal observations: after count steps the older
    /// state keeps weight (1 − alpha)^count and the batch takes the rest, so one
    /// decay, one blend and one mass update stand in for the count-step loop. A
    /// fresh statistic seeds itself with the value at full weight, the first
    /// observation reading itself exactly.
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
    /// Same alpha: the merge is exact. Every older observation of this statistic
    /// decays by an extra (1 − alpha)^(other's count), because the other's
    /// observations now sit after it, while the other's own weights are untouched.
    /// The stored value and mass fold by exactly that shift, so the result reads the
    /// exponentially weighted average of this statistic's observations followed by
    /// the other's, with Nobs the sum of the counts.
    ///
    /// Different alpha: the exact combine cannot mix two decays, so the merge throws
    /// and leaves this statistic alone. An incompatible merge is an error, not a
    /// silent approximation; a caller who wants the approximation opts in with
    /// <see cref="InexactMerge"/>.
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
    /// Merges another exponentially weighted mean into this one, replaying the
    /// other's value and count through this statistic's fold when the smoothing
    /// factors differ.
    /// </summary>
    /// <param name="exponentiallyWeightedMean">The other statistic to merge in. It
    /// may carry any smoothing factor.</param>
    /// <remarks>
    /// Same alpha: this method merges exactly like <see cref="Merge"/>, so an
    /// aligned pair pays nothing for the approximation.
    ///
    /// Different alphas: the other's history cannot sit on this decay, so the
    /// method replays its summary — the other's exponentially weighted value, taken
    /// at the other's observation count — through this statistic's fold. What stays
    /// exact: the observation counts, and the replay itself, which equals a
    /// weighted fit of the other's value. What is approximate: the other's history,
    /// because one weighted average stands in for that whole run of observations.
    /// A caller who needs the other's shape should keep one alpha on both sides and
    /// use <see cref="Merge"/>.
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
