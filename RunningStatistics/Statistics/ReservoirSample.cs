using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// Holds a uniform random sample of the observations fitted so far. The reservoir keeps at
/// most <see cref="SampleSize"/> items, so its state never grows. After n observations every
/// one sits in the sample with probability min(n, k) / n.
/// </summary>
/// <remarks>
/// While the stream is shorter than the reservoir, the sample is the whole stream in fit
/// order. Past that, each new observation replaces a random slot with probability k / n
/// (Vitter's Algorithm R).
///
/// A merge requires equal sample sizes. With both reservoirs full, each slot keeps its item in
/// proportion to the two observation counts. While one is still filling, the merge draws from
/// the two pools by their share of observations. The merge is order-tolerant but not bitwise
/// commutative.
///
/// The default constructor draws from <c>Random.Shared</c>, so default samples differ across
/// runs. Pass a seed or your own <c>Random</c> for reproducible draws.
/// </remarks>
public sealed class ReservoirSample<TObs> : RunningStatisticBase<TObs, ReservoirSample<TObs>>
    where TObs : notnull
{
    private readonly List<TObs> _values;
    private readonly int _sampleSize;
    private long _nobs;
    private readonly Random _rng;

    /// <summary>
    /// The smallest sample size allowed.
    /// </summary>
    private const int MinSampleSize = 1;

    /// <summary>
    /// The largest sample size allowed.
    /// </summary>
    private const int MaxSampleSize = 1 << 20;

    /// <summary>
    /// Creates a reservoir of the given size drawing from <c>Random.Shared</c>. Draws differ
    /// between runs; use a seed constructor for reproducible draws.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="sampleSize"/> is outside 1 to 2^20.
    /// </exception>
    public ReservoirSample(int sampleSize)
    {
        _sampleSize = CheckedSampleSize(sampleSize);
        _rng = Random.Shared;
        _values = new List<TObs>(_sampleSize);
    }

    /// <summary>
    /// Creates a reservoir of the given size with a private random generator of the given
    /// seed. Every run draws the same sequence.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="sampleSize"/> is outside 1 to 2^20.
    /// </exception>
    public ReservoirSample(int sampleSize, int seed)
    {
        _sampleSize = CheckedSampleSize(sampleSize);
        _rng = new Random(seed);
        _values = new List<TObs>(_sampleSize);
    }

    /// <summary>
    /// Creates a reservoir of the given size drawing from a caller's generator.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="sampleSize"/> is outside 1 to 2^20.
    /// </exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="rng"/> is null.</exception>
    public ReservoirSample(int sampleSize, Random rng)
    {
        Require.NotNull(rng, nameof(rng));
        _sampleSize = CheckedSampleSize(sampleSize);
        _rng = rng;
        _values = new List<TObs>(_sampleSize);
    }

    private static int CheckedSampleSize(int sampleSize)
    {
        if (sampleSize < MinSampleSize || sampleSize > MaxSampleSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sampleSize), sampleSize,
                $"The sample size must be between {MinSampleSize} and {MaxSampleSize}. " +
                "A reservoir of zero samples nothing, and past a million items a " +
                "plain collection of the stream is the better choice.");
        }

        return sampleSize;
    }

    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the reservoir's capacity: the most items the sample can hold.
    /// </summary>
    public int SampleSize => _sampleSize;

    /// <summary>
    /// Gets the number of items in the sample so far: min(Nobs, SampleSize).
    /// </summary>
    public int SampleCount => _values.Count;

    /// <summary>
    /// Gets a copy of the sample. While the stream is shorter than the reservoir this is the
    /// whole stream in fit order; past that it is the reservoir in slot order.
    /// </summary>
    public List<TObs> Sample => new(_values);

    /// <summary>
    /// Adds one observation to the stream. The first k observations fill the reservoir, and
    /// later ones take a random slot with probability k / n.
    /// </summary>
    public override void Fit(TObs value)
    {
        UncheckedFit(value, 1);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(TObs value)
    {
        UncheckedFit(value, 1);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A count is that many copies of the value, each at its own position in the stream. The
    /// route runs Algorithm R for each copy, so it ends where the same number of single fits
    /// does.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="count"/> is negative.
    /// </exception>
    public override void Fit(TObs value, long count)
    {
        Require.NonNegative(count);
        if (count == 0) return;
        UncheckedFit(value, count);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(TObs value, long count)
    {
        for (var i = 0L; i < count; i++)
        {
            checked { _nobs++; }
            if (_nobs <= _sampleSize)
            {
                _values.Add(value);
            }
            else
            {
                // Observation n owns the slot drawn below with probability k / n:
                // the draw spans the whole stream, so a late observation is only
                // more likely to be seen than to be kept.
                var slot = _rng.NextInt64(_nobs);
                if (slot < _values.Count) _values[(int)slot] = value;
            }
        }
    }

    /// <summary>
    /// Empties the sample and returns the count to zero. The random generator keeps its
    /// state, so later fits continue its sequence.
    /// </summary>
    public override void Reset()
    {
        _nobs = 0;
        _values.Clear();
    }

    /// <inheritdoc/>
    public override ReservoirSample<TObs> CloneEmpty() => new(_sampleSize, _rng);

    /// <summary>
    /// Merges another reservoir into this one, so the sample stands for both streams. Both
    /// reservoirs must have the same sample size.
    /// </summary>
    /// <remarks>
    /// With both reservoirs full, each slot keeps this reservoir's item in proportion to the
    /// two observation counts, and otherwise takes the other reservoir's item from that slot.
    /// The result is uniform over both streams. The merge is order-tolerant but not bitwise
    /// commutative, because each direction spends its own random draws.
    ///
    /// While one reservoir is still filling, the merge draws without replacement from the two
    /// pools, weighting each item by its stream's share of the pool.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Thrown when the other reservoir has a different sample size. This
    /// reservoir keeps its state when the merge throws.
    /// </exception>
    public override void Merge(ReservoirSample<TObs> other)
    {
        if (_sampleSize != other._sampleSize)
        {
            throw new ArgumentException(
                "Reservoirs must have the same sample size to be merged: their slots " +
                $"do not correspond. This one has sample size {_sampleSize} and the other {other.SampleSize}.",
                nameof(other));
        }

        var n2 = other._nobs;
        if (n2 == 0) return;

        // The fit path keeps min(nobs, k) slots, so n1 == 0 already means an empty
        // reservoir: the merge of nothing and something is something, copied in
        // order and without draws. The base class Clone leans on this route, and
        // that is what makes a clone's contents bitwise equal to its source's.
        if (_nobs == 0)
        {
            for (var j = 0; j < other._values.Count; j++) _values.Add(other._values[j]);
            checked { _nobs += n2; }
            return;
        }

        var n1 = _nobs;
        var a = _values.Count;
        var b = other._values.Count;

        checked { _nobs += n2; }

        if (a == _sampleSize && b == _sampleSize)
        {
            // Slot-wise swap, the OnlineStats.jl merge. rand() past the keep
            // probability hands this slot the other reservoir's item; the
            // probability below is this stream's share of the merged count.
            var keepOurs = (double)n1 / ((double)n1 + (double)n2);
            for (var j = 0; j < a; j++)
            {
                if (_rng.NextDouble() >= keepOurs) _values[j] = other._values[j];
            }

            return;
        }

        // Weighted fallback: one reservoir is still filling, so the pools have
        // different shapes. Each item represents its stream's observations per
        // slot, and the merge draws the target items without replacement, one
        // weighted pick at a time.
        var target = (int)Math.Min((long)_sampleSize, (long)other._nobs + n1);
        var poolA = new List<TObs>(_values);
        var poolB = new List<TObs>(other._values);
        var weightA = (double)n1 / a;
        var weightB = (double)n2 / b;
        _values.Clear();
        for (var t = 0; t < target; t++)
        {
            var fromA = _rng.NextDouble() * (poolA.Count * weightA + poolB.Count * weightB) < poolA.Count * weightA;
            var chosen = fromA ? _rng.Next(poolA.Count) : _rng.Next(poolB.Count);
            if (fromA)
            {
                _values.Add(poolA[chosen]);
                // Swap the drawn slot to the pool's tail so the next draw never
                // sees it, without shifting the rest of the pool.
                poolA[chosen] = poolA[poolA.Count - 1];
                poolA.RemoveAt(poolA.Count - 1);
            }
            else
            {
                _values.Add(poolB[chosen]);
                poolB[chosen] = poolB[poolB.Count - 1];
                poolB.RemoveAt(poolB.Count - 1);
            }
        }
    }

    public override string ToString() => base.ToString() + $" | SampleSize={SampleSize}, SampleCount={SampleCount}";
}
