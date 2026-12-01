using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// <para>
/// Holds a uniform random sample of the observations fitted so far. The reservoir
/// keeps at most <see cref="SampleSize"/> items, and that state never grows, however
/// long the stream is. After n observations every observation sits in the sample with
/// probability min(n, k) / n, so the sample is unbiased for the whole stream: it says
/// as much about the beginning as about the end.
/// </para>
/// <para>
/// While the stream is shorter than the reservoir the sample is the whole stream, in
/// fit order. Past that, observation number n takes a slot drawn evenly from the
/// reservoir's indices with probability k / n — Algorithm R of Jeffrey Vitter's 1985
/// paper ("Random sampling with a reservoir", <see href="https://dl.acm.org/doi/10.1145/3147.3165">
/// https://dl.acm.org/doi/10.1145/3147.3165</see>). A one-line induction proves the
/// uniformity: observation i arrives with probability k / i and then survives every
/// later replacement step, whose probabilities telescope to i / n.
/// </para>
/// <para>
/// This mirrors the <c>ReservoirSample</c> in OnlineStats.jl: the constructor takes
/// the sample size k, <c>fit!</c> runs Algorithm R, the merge swaps slots at random
/// weighted by the observation counts, and the readout is the sample itself.
/// </para>
/// </summary>
/// <remarks>
/// <para>
/// The state is the reservoir alone: min(n, k) items. <see cref="Nobs"/> counts
/// every observation, not just the ones in the sample. A merge requires equal sample
/// sizes, and merging two reservoirs weighted by their observation counts keeps
/// every observation's inclusion probability at k / (n1 + n2) when both reservoirs
/// are full. When one is still filling, the merge falls back to a weighted draw from
/// the two pools by each reservoir's observations-per-slot share; that draw is close
/// to uniform, but the exact marginal is only guaranteed on the slot-wise path. The
/// merge is order-tolerant: both merge directions draw from the same distribution,
/// but not from the same random bits.
/// </para>
/// <para>
/// The default constructor draws from <c>Random.Shared</c>: the process-wide random
/// generator, seeded at random. Default reservoirs therefore read back differently
/// across runs. Hand the constructor a seed, or your own <c>Random</c>, when you
/// need reproducible draws. A clone shares its source's generator: its draws
/// continue the same stream rather than restart from a seed, and a
/// <see cref="CloneEmpty"/> fed into a <see cref="Merge"/> is exactly reproducible
/// only while nobody else consumes that generator between the two calls.
/// </para>
/// <para>
/// The <see cref="Fit(IEnumerable&lt;TObs&gt;)" /> batch routes fold into a fresh
/// reservoir that shares this one's generator and merge that reservoir in, so a
/// batch counts as a stream of its own under the merge rule above. A weighted
/// <see cref="Fit(TObs, long)" /> fits count copies, each holding its own position
/// in the stream and drawing its own replacement slot: it ends exactly where the
/// same number of single fits does, with the same generator state.
/// </para>
/// </remarks>
public sealed class ReservoirSample<TObs> : RunningStatisticBase<TObs, ReservoirSample<TObs>>
    where TObs : notnull
{
    private readonly List<TObs> _values;
    private readonly int _sampleSize;
    private long _nobs;
    private readonly Random _rng;

    /// <summary>
    /// A reservoir must hold at least one item: k of 0 samples nothing, and a
    /// caller who wants no sample can afford to keep no reservoir at all.
    /// </summary>
    private const int MinSampleSize = 1;

    /// <summary>
    /// Reservoir ceiling: a million items. Past this the reservoir is a million-
    /// item collection, and keeping a plain collection of the stream — with exact
    /// statistics inside it — is the better choice.
    /// </summary>
    private const int MaxSampleSize = 1 << 20;

    /// <summary>
    /// Creates a reservoir of the given size drawing from <c>Random.Shared</c>.
    /// Draws from that generator differ between runs; see the seed constructors
    /// for reproducible draws.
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
    /// Creates a reservoir of the given size with a private random generator of
    /// the given seed: every run draws the same sequence.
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
    /// Share a generator on purpose when reservoirs must draw the same stream
    /// (or a fixed seed's sequence); hand a fresh one when they must not.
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
    /// The reservoir's capacity k: the most items the sample can hold.
    /// </summary>
    public int SampleSize => _sampleSize;

    /// <summary>
    /// The number of items in the sample so far: min(Nobs, SampleSize).
    /// </summary>
    public int SampleCount => _values.Count;

    /// <summary>
    /// The sample itself. While the stream is shorter than the reservoir this is
    /// the whole stream, in fit order; past that it is the reservoir, in slot
    /// order, which is not the stream's order. The readout returns a copy, so
    /// later fits cannot change what a caller already read.
    /// </summary>
    public List<TObs> Sample => new(_values);

    /// <summary>
    /// Advances the stream by one observation. Algorithm R: the first k
    /// observations take the reservoir's slots in order, and observation n
    /// afterwards takes a random slot with probability k / n.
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
    /// A count is count copies of the value, each at its own position in the
    /// stream: the route runs count Algorithm R steps, so it ends where the same
    /// number of single fits does, drawing the same slots from the generator
    /// state it started from. Later copies can even sit beside earlier ones,
    /// because a repeated observation is part of the stream several times.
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
    /// Forgets every observation: the sample empties and the count returns to
    /// zero. The generator keeps its state, so a reservoir refitted after a
    /// reset continues drawing from where it left off.
    /// </summary>
    public override void Reset()
    {
        _nobs = 0;
        _values.Clear();
    }

    /// <inheritdoc/>
    public override ReservoirSample<TObs> CloneEmpty() => new(_sampleSize, _rng);

    /// <summary>
    /// Merges another reservoir into this one, so the sample stands for both
    /// streams. The two reservoirs must have the same sample size: slots only
    /// correspond between reservoirs of the same shape.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both reservoirs full, the OnlineStats.jl merge: each slot keeps this
    /// reservoir's item with probability n1 / (n1 + n2), otherwise it takes the
    /// other reservoir's item from the same slot. An item already in this
    /// reservoir, there with probability k / n1, then stays with probability
    /// k / (n1 + n2): uniform over both streams. The merge is order-tolerant —
    /// both directions draw from the same distribution — but not bitwise
    /// commutative, because each direction spends its own random draws.
    /// </para>
    /// <para>
    /// When one reservoir is still filling, its slots do not cover a full
    /// reservoir's worth of stream, so the merge draws without replacement from
    /// the two pools instead, weighting every item by its stream's share of the
    /// pool (that stream's count divided by its slot count). Every item of a
    /// pool then enters near-proportionally to that share; the exact k / (n1 + n2)
    /// marginal above is guaranteed on the slot-wise path only.
    /// </para>
    /// <para>
    /// A weighted fit inside the batch routes reaches this merge through the
    /// base class fold, so a batch merge spends this reservoir's draws too:
    /// reproducible batch behavior belongs to a reservoir with its own seeded
    /// generator nothing else shares.
    /// </para>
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

    public override string ToString() => base.ToString() + $" | k={SampleSize}, sample={SampleCount}";
}
