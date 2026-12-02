using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// Estimates how many times an observation occurred in the stream. The sketch keeps a fixed
/// number of counters, so its state never grows. The readout never undercounts, and its
/// error stays small when the sketch is wide enough for the stream.
/// </summary>
/// <remarks>
/// A count-min sketch (Cormode and Muthukrishnan). Each observation hashes to one counter in
/// each of k families, and the readout is the smallest of those k counters.
///
/// A merge adds the counters cell for cell, so the result reads as if one sketch had seen
/// both streams in turn. Both sketches must have the same shape.
///
/// The built-in hash of a string is seeded per process, so string readouts can differ across
/// runs. Pass your own hash when you need reproducible readouts.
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
    /// The smallest number of hash families allowed.
    /// </summary>
    private const int MinNumHash = 1;

    /// <summary>
    /// The largest number of hash families allowed.
    /// </summary>
    private const int MaxNumHash = 1024;

    /// <summary>
    /// The smallest width allowed for one family.
    /// </summary>
    private const int MinWidth = 4;

    /// <summary>
    /// The largest width allowed for one family.
    /// </summary>
    private const int MaxWidth = 1 << 20;

    /// <summary>
    /// The total counter budget for one sketch.
    /// </summary>
    private const int MaxCells = 1 << 22;

    /// <summary>
    /// The family count of the default constructor.
    /// </summary>
    private const int DefaultNumHash = 50;

    /// <summary>
    /// The counters per family of the default constructor.
    /// </summary>
    private const int DefaultWidth = 1000;

    /// <summary>
    /// The step between one family's hash and the next.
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
    /// The number of hash families.
    /// </summary>
    public int NumHash => _numHash;

    /// <summary>
    /// Gets the counters per family. A wider sketch gives smaller error.
    /// </summary>
    public int Width => _width;

    /// <summary>
    /// Gets the upper bound on how many times this estimator has seen an item. The readout
    /// is the smallest of the item's k counters.
    /// </summary>
    /// <remarks>
    /// The readout never sits below the true count, because the item raised all k of its
    /// own counters. Its excess over the truth comes from collisions with other items.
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
    /// Gets the number of counters the state holds: the family count times the width.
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
    /// Fits an observation with a count. The result matches that many single fits.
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
    /// Adds the other estimator's counters in cell for cell. The result reads as if one
    /// estimator had seen both streams in turn.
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

    public override string ToString() => base.ToString() + $" | NumHash={NumHash}, Width={Width}";

    /// <summary>
    /// Hashes one observation and raises its counter in every family by the count.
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
    /// The default hash: the built-in hash of the value pushed through a strong bit mixer,
    /// the same convention as <see cref="HyperLogLog"/>.
    /// </summary>
    private static ulong DefaultHash(TObs value)
    {
        var z = (ulong)value.GetHashCode();
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>
    /// Gets one family's counter index for a hash: the family index steps the hash, and the
    /// result is reduced to the family's width.
    /// </summary>
    internal static int Cell(ulong hash, int family, int width)
    {
        var z = hash + GoldenRatio * (ulong)(family + 1);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return (int)((z ^ (z >> 31)) % (ulong)width);
    }
}
