using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// <para>
/// Estimates how many times an observation occurred in the stream. The sketch keeps
/// k families of w counters each, and that state never grows, however long the stream
/// is. The readout <see cref="Count(TObs)"/> is an upper bound on the true number of
/// occurrences: it never undercounts, and its excess over the truth stays small when
/// the width is large enough for the stream.
/// </para>
/// <para>
/// The layout is the count-min sketch of Cormode and Muthukrishnan.
/// <see href="https://doi.org/10.1016/j.jalgor.2003.12.001">"An improved data stream
/// summary: the count-min sketch and its applications"</see>. Each family hashes the
/// observation to one of its w counters and raises it. The readout takes the minimum
/// over the k families: a heavy item can be inflated by at most the collisions inside
/// one family, and the minimum keeps the least inflated family. This mirrors the
/// <c>CountMinSketch</c> in OnlineStats.jl, which fits every family per observation and
/// reads the minimum back.
/// </para>
/// <para>
/// The guarantee has two halves. The bound one way is unconditional: every observation
/// raised all k of its own counters, so <see cref="Count(TObs)"/> never reads below
/// the true count. The other half needs the hashing to behave like independent uniform
/// maps: with width w and k families, a stream of n observations puts an excess above
/// εn on <see cref="Count(TObs)"/> with probability at most 2^-k once w ≥ 2/ε. The
/// default construction derives the k families from one strong 64-bit hash with fixed
/// per-family constants; they are deterministic mixes, not separately seeded hash
/// functions, so read the bound as the standard statement under the usual uniform-
/// hashing assumption.
/// </para>
/// </summary>
/// <remarks>
/// <para>
/// The state is the counter array alone: k times w counts, 8 bytes apiece.
/// A merge sums the counters cell for cell, so the merged sketch reads exactly what
/// one sketch would read had it seen both streams one after another. That keeps
/// <see cref="Count(TObs)"/> an upper bound on the combined stream's counts, with
/// the same error rule. OnlineStats.jl merges the same way. Merging is commutative
/// and associative because cell-wise addition is, and a merge requires equal k and
/// equal w: counters only correspond between sketches of the same shape.
/// </para>
/// <para>
/// The default hash of a <see cref="TObs"/> is its built-in hash pushed through a
/// strong 64-bit bit mixer, the same convention as <see cref="HyperLogLog"/>. The
/// built-in hash of a string is seeded at random per process, so string streams read
/// differently across runs; hand the constructor your own hash when you need
/// reproducible readouts. Numeric observations hash deterministically.
/// </para>
/// </remarks>
public sealed class CountMinSketch<TObs> : RunningStatisticBase<TObs, CountMinSketch<TObs>>
    where TObs : notnull
{
    private readonly long[] _counters;
    private readonly int _numHash;
    private readonly int _width;
    private long _nobs;
    private readonly Func<TObs, ulong> _hasher;

    /// <summary>
    /// The hash families are always worth having at least one of: below that the
    /// readout has no minimum to take.
    /// </summary>
    private const int MinNumHash = 1;

    /// <summary>
    /// Family count ceiling: past this the fit path spends its whole time in
    /// hashing, and the accuracy of the minimum is already settled by the width.
    /// </summary>
    private const int MaxNumHash = 1024;

    /// <summary>
    /// Width floor: a handful of counters per family inflates every readout by
    /// near the whole stream, so such a sketch says nothing.
    /// </summary>
    private const int MinWidth = 4;

    /// <summary>
    /// Width ceiling for one family: a quarter of a million counters.
    /// </summary>
    private const int MaxWidth = 1 << 20;

    /// <summary>
    /// The total counter budget: 2^22 counts, 32 MB of state. The error rule is a
    /// property of one family's width and of the family count taken on their own,
    /// so the product is what bounds memory, and more than this budget buys
    /// accuracy no readout here would use.
    /// </summary>
    private const int MaxCells = 1 << 22;

    /// <summary>
    /// The family count of the default constructor, OnlineStats.jl's nhash default.
    /// With the width below, 2^-50 is far past any δ worth asking for; the family
    /// count mostly buys robustness against unlucky hash collisions.
    /// </summary>
    private const int DefaultNumHash = 50;

    /// <summary>
    /// The counters per family of the default constructor, OnlineStats.jl's hashlength
    /// default: an error of 0.4% of the stream at the 2/ε width rule, for 400 KB of
    /// state at 50 families.
    /// </summary>
    private const int DefaultWidth = 1000;

    /// <summary>
    /// The 64-bit golden ratio: the step between one family's hash and the next.
    /// Adding consecutive multiples of it walks the 64-bit space in evenly
    /// spread positions, the splitmix64 stream's step.
    /// </summary>
    private const ulong GoldenRatio = 0x9E3779B97F4A7C15UL;

    /// <summary>
    /// Creates an estimator with the default shape: 50 families of 1000 counters.
    /// </summary>
    public CountMinSketch()
    {
        _numHash = DefaultNumHash;
        _width = DefaultWidth;
        _hasher = DefaultHash;
        _counters = new long[_numHash * _width];
    }

    /// <summary>
    /// Creates an estimator with the given number of hash families and the default
    /// width.
    /// </summary>
    /// <param name="numHash">Hash families, each with its own counter array.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="numHash"/> is outside 1 to 1024, or when the
    /// counter budget is exceeded.
    /// </exception>
    public CountMinSketch(int numHash)
    {
        CheckedShape(numHash, DefaultWidth);
        _numHash = numHash;
        _width = DefaultWidth;
        _hasher = DefaultHash;
        _counters = new long[_numHash * _width];
    }

    /// <summary>
    /// Creates an estimator with the given number of hash families and width.
    /// </summary>
    /// <param name="numHash">Hash families, each with its own counter array.</param>
    /// <param name="width">Counters per family.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="numHash"/> is outside 1 to 1024, when
    /// <paramref name="width"/> is outside 4 to 2^20, or when the counter budget is
    /// exceeded.
    /// </exception>
    public CountMinSketch(int numHash, int width)
    {
        CheckedShape(numHash, width);
        _numHash = numHash;
        _width = width;
        _hasher = DefaultHash;
        _counters = new long[_numHash * _width];
    }

    /// <summary>
    /// Creates an estimator with the default shape and a caller-supplied hash.
    /// </summary>
    /// <param name="hasher">
    /// A 64-bit hash for the observation type. It must agree with the hashes of any
    /// estimator this one is merged with, so a stream re-fitted under another hash
    /// reads back through this estimator only when the hashes agree.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="hasher"/> is null.</exception>
    public CountMinSketch(Func<TObs, ulong> hasher)
    {
        Require.NotNull(hasher, nameof(hasher));
        _numHash = DefaultNumHash;
        _width = DefaultWidth;
        _hasher = hasher;
        _counters = new long[_numHash * _width];
    }

    /// <summary>
    /// Creates an estimator with the given number of hash families, width and a
    /// caller-supplied hash.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="numHash"/> or <paramref name="width"/> is out of
    /// range, or when the counter budget is exceeded.
    /// </exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="hasher"/> is null.</exception>
    public CountMinSketch(int numHash, int width, Func<TObs, ulong> hasher)
    {
        Require.NotNull(hasher, nameof(hasher));
        CheckedShape(numHash, width);
        _numHash = numHash;
        _width = width;
        _hasher = hasher;
        _counters = new long[_numHash * _width];
    }

    private static void CheckedShape(int numHash, int width)
    {
        if (numHash < MinNumHash || numHash > MaxNumHash)
        {
            throw new ArgumentOutOfRangeException(
                nameof(numHash), numHash,
                $"Number of hash families must be between {MinNumHash} and {MaxNumHash}. " +
                "One family leaves the readout with no minimum to take, and past the " +
                "ceiling the fit path spends all its time hashing.");
        }

        if (width < MinWidth || width > MaxWidth)
        {
            throw new ArgumentOutOfRangeException(
                nameof(width), width,
                $"Width must be between {MinWidth} and {MaxWidth}. Below the floor a " +
                "family's counters inflate every readout by near the whole stream.");
        }

        if ((long)numHash * width > MaxCells)
        {
            throw new ArgumentOutOfRangeException(
                nameof(numHash), (long)numHash * width,
                $"The counter budget is {MaxCells} counters; {numHash} families of {width} " +
                "counters exceed it.");
        }
    }

    public override long Nobs => _nobs;

    /// <summary>
    /// The number of hash families: each family has its own counters, and the
    /// readout takes the minimum over them.
    /// </summary>
    public int NumHash => _numHash;

    /// <summary>
    /// The counters per family. The error rule reads the width directly: an excess
    /// above ε of the stream has probability at most 2^-k once the width reaches
    /// 2/ε.
    /// </summary>
    public int Width => _width;

    /// <summary>
    /// The upper bound on how many times this estimator has seen <paramref name="item"/>.
    /// The readout takes the smallest of the item's k cells.
    /// </summary>
    /// <remarks>
    /// The readout never sits below the true count: the item raised all k of its own
    /// cells while fitting. Above the truth it can carry at most the collisions other
    /// items took in the item's cells; with hashing behaving like independent uniform
    /// maps, one family's expected collision load is one width-part of the stream, and
    /// the minimum over k families puts an excess above ε of the stream there with
    /// probability at most 2^-k once the width reaches 2/ε.
    /// </remarks>
    public long Count(TObs item)
    {
        var hash = _hasher(item);
        var least = long.MaxValue;
        for (int cell = 0, family = 0; family < _numHash; family++, cell += _width)
        {
            var seen = _counters[cell + Cell(hash, family, _width)];
            if (seen < least) least = seen;
        }

        return least;
    }

    /// <summary>
    /// How many counters the state holds: the family count times the width.
    /// </summary>
    public int Cells => _counters.Length;

    public override void Fit(TObs value)
    {
        UncheckedFit(value, 1);
    }

    public override void UncheckedFit(TObs value)
    {
        UncheckedFit(value, 1);
    }

    public override void Fit(TObs value, long count)
    {
        Require.NonNegative(count);
        if (count == 0) return;
        UncheckedFit(value, count);
    }

    /// <summary>
    /// One observation lands in one cell per family, and each of those cells moves by
    /// the count. A weighted fit therefore lands exactly where that many single fits
    /// do, counter for counter.
    /// </summary>
    public override void UncheckedFit(TObs value, long count)
    {
        checked { _nobs += count; }
        if (count == 0) return;
        Observe(value, count);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        _nobs = 0;
        for (var i = 0; i < _counters.Length; i++) _counters[i] = 0;
    }

    public override CountMinSketch<TObs> CloneEmpty() => new(_numHash, _width, _hasher);

    /// <summary>
    /// Adds the other estimator's counters in cell for cell. The result reads exactly
    /// what one estimator would read had it seen both streams one after another, so
    /// <see cref="Count(TObs)"/> stays an upper bound on the combined stream's counts.
    /// This is the merge rule OnlineStats.jl uses.
    /// </summary>
    public override void Merge(CountMinSketch<TObs> other)
    {
        // Counters only correspond when the shapes agree: two sketches of different
        // shapes hash their streams into differently shaped arrays, and a cell-wise
        // sum between them is meaningless.
        if (_numHash != other.NumHash || _width != other.Width)
        {
            throw new ArgumentException(
                "Estimators must have the same number of hash families and width to be merged: " +
                $"their counters do not correspond. This one has {_numHash} families of {_width} " +
                $"counters and the other {other.NumHash} of {other.Width}.",
                nameof(other));
        }

        // The checked addition runs before any counter moves: every counter is bounded
        // by the observation total, so a count that survives this line cannot overflow
        // below, and a rejected merge leaves the estimator exactly as it was.
        checked { _nobs += other.Nobs; }

        for (var i = 0; i < _counters.Length; i++)
        {
            _counters[i] += other._counters[i];
        }
    }

    public override string ToString() => base.ToString() + $" | k={_numHash} w={_width}";

    /// <summary>
    /// Hashes one observation and raises its cell in every family by <paramref name="count"/>.
    /// </summary>
    private void Observe(TObs value, long count)
    {
        var hash = _hasher(value);
        for (int cell = 0, family = 0; family < _numHash; family++, cell += _width)
        {
            _counters[cell + Cell(hash, family, _width)] += count;
        }
    }

    /// <summary>
    /// The default 64-bit hash, the same convention as <see cref="HyperLogLog"/>: the
    /// built-in hash of the value pushed through the last three steps of splitmix64.
    /// Without the mixer, types whose built-in hash is close to identity, all the
    /// integer types among them, feed the sketch values whose low bits change and
    /// whose high bits do not.
    /// </summary>
    private static ulong DefaultHash(TObs value)
    {
        var z = (ulong)value.GetHashCode();
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>
    /// One family's cell for an observation's 64-bit hash: the family index steps the
    /// hash by consecutive multiples of the 64-bit golden ratio, and the result goes
    /// through the same splitmix64 finalizer the default hash ends with. The families
    /// are therefore deterministic mixes of one hash, not separately seeded functions;
    /// the unconditional half of the accuracy bound needs nothing more, and the
    /// probability half is the standard statement under uniform hashing. The tests
    /// project reaches this member through its access grant and recomputes the cells
    /// two-pass, so the reference and the sketch share one definition.
    /// </summary>
    internal static int Cell(ulong hash, int family, int width)
    {
        var z = hash + GoldenRatio * (ulong)(family + 1);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return (int)((z ^ (z >> 31)) % (ulong)width);
    }
}
