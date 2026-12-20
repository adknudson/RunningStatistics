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
/// proportion to the two observation counts. While one reservoir is still filling, the merge
/// replays the partial side's observations through Algorithm R onto the other side's sample. The
/// merge is order-tolerant but not bitwise commutative.
///
/// Every draw comes from the process-wide <c>Random.Shared</c> generator. Samples are not
/// reproducible across runs, no seed is exposed, and <see cref="Reset"/> does not reset the
/// generator. Other reservoirs and other callers of <c>Random.Shared</c> advance the same
/// stream, so their draws change this reservoir's future samples.
/// </remarks>
public sealed class ReservoirSample<TObs> : RunningStatisticBase<TObs, ReservoirSample<TObs>>
    where TObs : notnull
{
    private readonly List<TObs> _values;
    private readonly int _sampleSize;
    private long _nobs;

    /// <summary>
    /// The smallest sample size allowed.
    /// </summary>
    private const int MinSampleSize = 1;

    /// <summary>
    /// The largest sample size allowed.
    /// </summary>
    private const int MaxSampleSize = 1 << 20;

    /// <summary>
    /// Creates a reservoir of the given size. Draws come from <c>Random.Shared</c>, so samples
    /// are not reproducible across runs.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="sampleSize"/> is outside 1 to 2^20.
    /// </exception>
    public ReservoirSample(int sampleSize)
    {
        _sampleSize = CheckedSampleSize(sampleSize);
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
                var slot = Random.Shared.NextInt64(_nobs);
                if (slot < _values.Count) _values[(int)slot] = value;
            }
        }
    }

    /// <summary>
    /// Empties the sample and returns the count to zero. The generator is not reset: later
    /// draws continue from <c>Random.Shared</c> and are not reproducible.
    /// </summary>
    public override void Reset()
    {
        _nobs = 0;
        _values.Clear();
    }

    /// <inheritdoc/>
    public override ReservoirSample<TObs> CloneEmpty() => new(_sampleSize);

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
    /// While one reservoir is still filling, the merge replays the partial side's observations
    /// through Algorithm R onto the other side's sample.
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

        if (a == _sampleSize && b == _sampleSize)
        {
            checked { _nobs += n2; }
            // Slot-wise swap, the OnlineStats.jl merge. rand() past the keep
            // probability hands this slot the other reservoir's item; the
            // probability below is this stream's share of the merged count.
            var keepOurs = (double)n1 / ((double)n1 + (double)n2);
            for (var j = 0; j < a; j++)
            {
                if (Random.Shared.NextDouble() >= keepOurs) _values[j] = other._values[j];
            }

            return;
        }

        // A reservoir that is not full holds every observation of its stream.
        // When the other side is full, take its uniform sample as the base and
        // replay this side's observations; otherwise this side already is a
        // uniform sample of its stream, so replay the other side onto it.
        if (b == _sampleSize)
        {
            var replay = new List<TObs>(_values);
            _values.Clear();
            _values.AddRange(other._values);
            var total = n2;
            for (var j = 0; j < replay.Count; j++) ReplayOne(replay[j], ref total);
            _nobs = total;
            return;
        }

        // Either this side is full, or both sides are partial and hold their
        // whole streams. Replaying the other observations runs Algorithm R
        // over the union in each case.
        {
            var total = n1;
            for (var j = 0; j < b; j++) ReplayOne(other._values[j], ref total);
            _nobs = total;
        }
    }

    private void ReplayOne(TObs value, ref long total)
    {
        checked { total++; }
        if (total <= _sampleSize)
        {
            _values.Add(value);
            return;
        }

        var slot = Random.Shared.NextInt64(total);
        if (slot < _values.Count) _values[(int)slot] = value;
    }

    public override string ToString() => base.ToString() + $" | SampleSize={SampleSize}, SampleCount={SampleCount}";
}
