using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// <para>
/// A weighted moving average over a fixed window. The newest observation in the
/// window carries weight <c>n</c>, the next weight <c>n − 1</c>, down to weight
/// <c>1</c> for the oldest, and the readout is the sum of <c>i·x_i</c> over the
/// window divided by <c>n(n + 1)/2</c>. This is the classical triangular ramp
/// weighting that market toolkits call WMA. OnlineStats.jl has no WMA type in its
/// current sources (checked through v1.7.2 in November 2026); its <c>MovingWindow</c>
/// and <c>CircBuff</c> keep the same O(n) state, and the ramp above is the readout
/// the issue names.
/// </para>
/// <para>
/// While the window is not yet full the average runs over what the stream has:
/// weights <c>1..k</c> for the <c>k</c> observations fitted so far, divided by
/// <c>k(k + 1)/2</c>. Before the first observation the readout is <c>NaN</c>,
/// never a throw, so a partially filled window reads a partially weighted
/// average instead of failing.
/// </para>
/// </summary>
/// <remarks>
/// <para>
/// The value is recomputed from the window on every read, with compensated
/// summation. There is no running weighted sum to drift: after a million
/// observations the readout still matches a from-scratch pass over the window.
/// A read costs one pass over the window — O(window) per read, O(1) per single
/// fit — because the window, not the stream, is the state.
/// </para>
/// <para>
/// The guarantees that hold after every route — fit, weighted fit, batch, merge,
/// reset or clone: the window holds exactly the last <c>min(Nobs, window)</c>
/// observations, oldest first, in order; the value is the ramp-weighted average of
/// the window with the partial rule above; and Nobs counts every observation ever
/// fitted.
/// </para>
/// <para>
/// <see cref="Merge"/> requires both statistics to share one window. It replays
/// the other statistic's window through this one, and that replay is exact for
/// everything this class can read out afterwards: the merged window holds exactly
/// the last <c>min(nobs_this + nobs_other, window)</c> observations of the two
/// streams end to end, because neither stream's kept tail is shorter than what the
/// merged window needs. What the merge loses — observations older than either
/// window — never influences this class's readout even without a merge, so nothing
/// observable is lost. Different windows: the merge throws and leaves this
/// statistic alone, the house policy that an incompatible merge is an error; a
/// caller who wants a merge across window sizes opts in with <see cref="InexactMerge"/>,
/// whose replay keeps this statistic's own window and is exact whenever the
/// other's window is at least as wide.
/// </para>
/// </remarks>
public sealed class WeightedMovingAverage : RunningStatisticBase<double, WeightedMovingAverage>
{
    private long _nobs;
    private readonly int _windowSize;
    private readonly double[] _ring;

    // The window is the ring read oldest to newest starting at _start, over the
    // first _filled slots: _filled is min(Nobs, window). While the ring is not
    // full, values sit at 0.._filled-1 oldest first and _start is 0; once it is
    // full, each write lands at _start and advances it, evicting the oldest.
    private int _start;
    private int _filled;

    /// <summary>
    /// Initializes a new instance of the <see cref="WeightedMovingAverage"/> class.
    /// </summary>
    /// <param name="windowSize">The window: the number of most recent observations
    /// the average runs over. Must be at least 1. The default 10 is a
    /// convenience; the readout cost of <see cref="Value"/> grows with this
    /// number.</param>
    ///
    /// <exception cref="ArgumentOutOfRangeException">Thrown when
    /// <paramref name="windowSize"/> is below 1. A window of zero would hold no
    /// observation for the readout.</exception>
    public WeightedMovingAverage(int windowSize = 10)
    {
        if (windowSize < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(windowSize), windowSize, "The window must be >= 1.");
        }

        _windowSize = windowSize;
        _ring = new double[_windowSize];
    }

    /// <summary>
    /// Gets the window size: the number of most recent observations the average
    /// runs over.
    /// </summary>
    public int WindowSize => _windowSize;

    /// <summary>
    /// Gets the observations in the window, oldest first: the last
    /// <c>min(Nobs, window)</c> observations fitted. The readout is fresh; the
    /// ring is the state.
    /// </summary>
    public IEnumerable<double> Window => CopyWindow();

    /// <inheritdoc/>
    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the weighted average of the window, or <see cref="double.NaN"/> when
    /// nothing has been fitted yet. The newest observation carries the largest
    /// weight; a partially filled window averages over what it has. The value is
    /// recomputed from the window on every read, with compensated summation, so
    /// nothing drifts on long streams; the read costs one pass over the window.
    /// </summary>
    public double Value => ComputeValue();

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
    /// <remarks>
    /// Only the last <c>window</c> copies of the value can sit in the window, so
    /// the weighted fit writes at most <c>window</c> copies and jumps the count:
    /// O(window) for any count, the same window a plain loop would end with.
    /// </remarks>
    public override void Fit(double value, long count)
    {
        Require.Finite(value);
        Require.NonNegative(count);
        if (count == 0) return;
        UncheckedFit(value, count);
    }

    public override void UncheckedFit(double value, long count)
    {
        checked { _nobs += count; }
        var writes = (int)Math.Min((long)_windowSize, count);
        for (var k = 0; k < writes; k++) Push(value);
    }

    public override void Reset()
    {
        _nobs = 0;
        _start = 0;
        _filled = 0;
    }

    public override WeightedMovingAverage CloneEmpty() => new(_windowSize);

    /// <summary>
    /// Merges another weighted moving average into this weighted moving average.
    /// </summary>
    /// <param name="weightedMovingAverage">The other statistic to merge in. It
    /// must track the same window size.</param>
    /// <remarks>
    /// Same window: the merge replays the other statistic's window, oldest first,
    /// through this statistic's ring. The merged window then holds exactly the
    /// last <c>window</c> observations of this statistic's stream followed by the
    /// other's: this statistic already kept its own last <c>window</c>, the other
    /// keeps its, and a merged window of <c>window</c> slots can reach back into
    /// neither stream past what that stream kept. So the readout afterwards equals
    /// what a single statistic fitted with both streams would read. Nobs adds
    /// exactly.
    ///
    /// Different window: the exact replay would change what this statistic's
    /// window means mid-stream, so the merge throws and leaves this statistic
    /// alone; an incompatible merge is an error, not a silent approximation. A
    /// caller who wants to merge across window sizes opts in with
    /// <see cref="InexactMerge"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when the other statistic tracks
    /// a different window size. This statistic keeps its state when the merge
    /// throws.</exception>
    public override void Merge(WeightedMovingAverage weightedMovingAverage)
    {
        if (_windowSize != weightedMovingAverage._windowSize)
        {
            throw new ArgumentException(
                "The two WeightedMovingAverage objects must track the same window size. " +
                $"Got {_windowSize} and {weightedMovingAverage.WindowSize}. Use InexactMerge to merge different windows.",
                nameof(weightedMovingAverage));
        }

        if (weightedMovingAverage._nobs == 0) return;

        checked { _nobs += weightedMovingAverage._nobs; }
        Replay(weightedMovingAverage);
    }

    /// <summary>
    /// Merges another weighted moving average into this weighted moving average,
    /// replaying the other statistic's window even when the window sizes differ.
    /// </summary>
    /// <param name="weightedMovingAverage">The other statistic to merge in. It
    /// may track any window size.</param>
    /// <remarks>
    /// Same window: this method merges exactly like <see cref="Merge"/>, so an
    /// aligned pair pays nothing for the general replay.
    ///
    /// Different windows: the replay puts the other statistic's window after this
    /// one's and keeps the last of this statistic's window size. When the other's
    /// window is at least as wide as this one's, the merged window is exactly the
    /// tail a single statistic fitted with both streams would hold, so the readout
    /// matches it. When the other's window is narrower, the other never kept the
    /// older part of its stream the merged window would need, so the readout
    /// approximates that tail: the merged window is this statistic's kept tail
    /// followed by the other's kept tail. Nobs adds exactly either way. What also
    /// differs from a shared-window merge is the window itself: the merged
    /// statistic reads over this statistic's window size, not the other's.
    /// </remarks>
    public void InexactMerge(WeightedMovingAverage weightedMovingAverage)
    {
        if (_windowSize == weightedMovingAverage._windowSize)
        {
            Merge(weightedMovingAverage);
            return;
        }

        if (weightedMovingAverage._nobs == 0) return;

        checked { _nobs += weightedMovingAverage._nobs; }
        Replay(weightedMovingAverage);
    }

    /// <summary>
    /// Pushes one value into the ring, evicting the oldest once the ring is full.
    /// </summary>
    private void Push(double value)
    {
        if (_filled < _windowSize)
        {
            _ring[_filled++] = value;
            return;
        }

        _ring[_start] = value;
        _start = (_start + 1) % _windowSize;
    }

    /// <summary>
    /// Fits every observation the other statistic kept, oldest first, into this
    /// statistic's ring. Counts were already added by the caller.
    /// </summary>
    private void Replay(WeightedMovingAverage weightedMovingAverage)
    {
        // The wrap belongs to the other statistic's own ring, whose window size
        // can differ from this one when InexactMerge got here.
        for (var j = 0; j < weightedMovingAverage._filled; j++)
        {
            var idx = weightedMovingAverage._start + j;
            if (idx >= weightedMovingAverage._windowSize) idx -= weightedMovingAverage._windowSize;
            Push(weightedMovingAverage._ring[idx]);
        }
    }

    private IEnumerable<double> CopyWindow()
    {
        var values = new double[_filled];
        for (var j = 0; j < _filled; j++)
        {
            var idx = _start + j;
            if (idx >= _windowSize) idx -= _windowSize;
            values[j] = _ring[idx];
        }

        return values;
    }

    /// <summary>
    /// Recomputes the ramp-weighted average from the ring, oldest to newest with
    /// weights 1..filled. Neumaier compensation keeps the pass honest when the
    /// window's values cancel; the division by the weight-triangle then makes the
    /// readout the average rather than the raw sum.
    /// </summary>
    private double ComputeValue()
    {
        if (_nobs == 0) return double.NaN;

        var sum = 0.0;
        var compensation = 0.0;
        for (var j = 0; j < _filled; j++)
        {
            var idx = _start + j;
            if (idx >= _windowSize) idx -= _windowSize;
            var term = (j + 1.0) * _ring[idx];
            var t = sum + term;
            if (Math.Abs(sum) >= Math.Abs(term)) compensation += (sum - t) + term;
            else compensation += (term - t) + sum;
            sum = t;
        }

        return (sum + compensation) / ((double)_filled * (_filled + 1) / 2.0);
    }

    public override string ToString() => base.ToString() + $" | Window={WindowSize}, Value={Value}";
}
