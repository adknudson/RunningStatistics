using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// The running mean of the observations fitted so far.
/// </summary>
public sealed class Mean : RunningStatisticBase<double, Mean>
{
    private long _nobs;
    private double _value;


    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the current average value, or <see cref="double.NaN"/> if <c>Nobs == 0</c>.
    /// </summary>
    public double Value => Nobs < 1 ? double.NaN : _value;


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
        checked { _nobs += count; }
        _value = Utils.Smooth(_value, value, (double)count / Nobs);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The fold runs in one pass over the collection, with no list and no buffer, so a one-shot
    /// generator works and a collection larger than memory works. Each observation is checked
    /// before it is folded, and the statistic is not touched until the whole batch has passed,
    /// so a rejected observation stops the read and leaves the statistic exactly as it was.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="values"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when one of the observations in the collection is NaN or infinity.
    /// </exception>
    public override void Fit(IEnumerable<double> values)
    {
        // One pass over the iterable, no List and no copy: the fold carries a correction beside
        // its total one observation at a time, so a batch of canceling terms keeps the ones a
        // plain fold would drop once the running total's spacing exceeds them. Each value is
        // checked before it is folded and the state is committed only after the whole batch
        // passed validation, so a value rejected mid-batch leaves the statistic exactly as it
        // was, and the count while folding supplies the weight the blend needs.
        Require.NotNull(values, nameof(values));
        
        var total = 0.0;
        var correction = 0.0;
        var count = 0L;
        
        foreach (var x in values)
        {
            Require.Finite(x);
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
            count++;
        }

        if (count == 0) return;
        
        checked { _nobs += count; }
        
        // The blend the batch path ran before: the batch weight over the merged count, and
        // the batch average read once, so the state update matches to the last bit.
        var g = (double)count / Nobs;
        var prior = _value;
        _value = prior + g * ((total + correction) / count - prior);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(IEnumerable<double> values)
    {
        // The same compensated fold for the unchecked route: skipping the per-value checks is
        // the only difference, the caller vouches for the values. The correction beside the
        // total has to stay, or a batch of canceling terms reads back the wrong average even
        // when every argument was valid to begin with.
        var total = 0.0;
        var correction = 0.0;
        var count = 0L;
        foreach (var x in values)
        {
            var t = total + x;
            if (Math.Abs(t) < double.PositiveInfinity)
            {
                var bvirt = t - total;
                var aver = t - bvirt;
                correction += (total - aver) + (x - bvirt);
            }

            total = t;
            count++;
        }

        if (count == 0) return;
        checked { _nobs += count; }
        var g = (double)count / Nobs;
        var prior = _value;
        _value = prior + g * ((total + correction) / count - prior);
    }

    public override void Reset()
    {
        _nobs = 0;
        _value = 0;
    }

    public override Mean CloneEmpty() => new();

    public override void Merge(Mean other)
    {
        checked { _nobs += other.Nobs; }
        _value = Nobs == 0 ? 0 : Utils.Smooth(_value, other._value, (double)other.Nobs / Nobs);
    }

    public override string ToString() => base.ToString() + $" | μ={Value}";
}