namespace RunningStatistics.Examples.Workarounds;

/// <summary>
/// Scenario for the DecayedMean below: a mean that discounts old observations. Every fit
/// weights the new observation with one and multiplies the whole old weight by the decay
/// factor. Merge of two decayed statistics is approximate, because the state has
/// forgotten the history that produced it, so an exact merge is impossible.
/// </summary>
public static class ExponentiallyDecayedMean
{
    /// <summary>
    /// Fits a seeded stream to one DecayedMean and reads the recent level back.
    /// </summary>
    public static void FitSeededStreamExample()
    {
        var rng = new Random(20251130);
        var decayed = new DecayedMean(0.2);

        // The decay factor sits on the statistic, so every fit discounts the whole old
        // weight by one fifth and gives the new observation weight one. The recent
        // observations keep the heavy share of the total weight, and the readout tracks
        // the recent level of the stream rather than the whole-stream average.
        for (var i = 0; i < 300; i++)
        {
            decayed.Fit(rng.NextDouble() * 100.0);
        }

        var recentLevel = decayed.Value;
        var fittedCount = decayed.Nobs;
    }

    /// <summary>
    /// Merges two decayed statistics and shows that the merged value is only an
    /// approximation.
    /// </summary>
    public static void MergeIsApproximateExample()
    {
        // Two decayed statistics each hold one half of a seeded stream. Both generators
        // set a fixed seed, so the two streams stay the same on every run.
        var first = new DecayedMean(0.2);
        var firstRng = new Random(20251130);
        for (var i = 0; i < 150; i++)
        {
            first.Fit(firstRng.NextDouble() * 100.0);
        }

        var second = new DecayedMean(0.2);
        var secondRng = new Random(20251131);
        for (var i = 0; i < 150; i++)
        {
            second.Fit(secondRng.NextDouble() * 100.0);
        }

        first.Merge(second);

        // The merge blends the two stored values by their decayed weights. It cannot
        // do better: each side keeps only a decayed weight and a blended value, and the
        // raw stream is gone. The other side enters the merge as one newest
        // observation. Nothing discounts that history at its own arrival times. An
        // exact merge is therefore impossible for this statistic. The observation
        // count stays exact. The value approximates what a full re-fit of both streams
        // would give.
        var mergedValue = first.Value;
        var mergedNobs = first.Nobs;
    }
}

/// <summary>
/// A mean that discounts old observations. Every fit weights the new observation with one
/// and multiplies the whole old weight by the decay factor, so the readout tracks the
/// recent level of the stream. The state keeps a decayed weight and a blended value, not
/// the stream. Merge of two of these statistics is approximate because the state has
/// forgotten the history that produced it. An exact merge is impossible.
/// </summary>
public sealed class DecayedMean : RunningStatisticBase<double, DecayedMean>
{
    /// <summary>
    /// The factor that discounts the whole old weight on every fit. Must sit between 0
    /// and 1. A small factor forgets the past fast, and a factor near 1 keeps it heavy.
    /// </summary>
    public double Decay { get; }

    private long _nobs;
    private double _value;
    private double _weight;

    public DecayedMean(double decay = 0.5)
    {
        if (decay <= 0 || decay >= 1)
        {
            throw new ArgumentException(
                $"The decay factor must sit between 0 and 1. Got {decay}.");
        }

        Decay = decay;
    }

    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the decayed mean, or NaN while no observation carries weight.
    /// </summary>
    public double Value => _weight > 0 ? _value : double.NaN;

    /// <summary>
    /// Fits one finite observation. The route checks the observation and throws before
    /// the statistic changes, so a rejected observation keeps the old state.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is NaN or infinity.
    /// </exception>
    public override void Fit(double value)
    {
        if (!(Math.Abs(value) < double.PositiveInfinity))
            throw new ArgumentException($"The observation must be finite. Got {value}.");
        UncheckedFit(value, 1);
    }

    public override void UncheckedFit(double value)
    {
        UncheckedFit(value, 1);
    }

    /// <summary>
    /// Fits one observation count times. The route validates both arguments and applies
    /// them only when both are valid.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is NaN or infinity.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="count"/> is negative.
    /// </exception>
    public override void Fit(double value, long count)
    {
        if (!(Math.Abs(value) < double.PositiveInfinity))
            throw new ArgumentException($"The observation must be finite. Got {value}.");
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), "Count must be non-negative.");
        if (count == 0) return;
        UncheckedFit(value, count);
    }

    /// <summary>
    /// Folds count copies of one value. The fit discounts the old total weight by the
    /// decay factor once per observation, and the new observations enter with weight
    /// one each.
    /// </summary>
    public override void UncheckedFit(double value, long count)
    {
        if (count == 0) return;

        checked { _nobs += count; }

        var discounted = _weight * Math.Pow(Decay, (double)count);
        var newWeight = discounted + (double)count;
        _value = _value + (value - _value) * ((double)count / newWeight);
        _weight = newWeight;
    }

    public override void Reset()
    {
        _nobs = 0;
        _value = 0;
        _weight = 0;
    }

    public override DecayedMean CloneEmpty() => new(Decay);

    /// <summary>
    /// Blends another decayed mean into this one. This merge is approximate: each side
    /// keeps only a decayed weight and a blended value. The state has forgotten the
    /// stream that produced them, so the other side can only enter as one newest
    /// observation. An exact merge is therefore impossible for this statistic. The
    /// observation count stays exact. The value approximates a full re-fit.
    /// </summary>
    public override void Merge(DecayedMean other)
    {
        var combined = _weight + other._weight;
        if (combined == 0) return;

        _value = _value + (other._value - _value) * (other._weight / combined);
        _weight = combined;
        checked { _nobs += other.Nobs; }
    }

    public override string ToString() => base.ToString() + $" | decayed mean={Value} (decay={Decay})";
}
