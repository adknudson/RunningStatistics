using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// A weighted moving average over a fixed window. The newest observation in the window carries
/// the largest weight, and the weights fall by one down to the oldest. The readout is the
/// weighted sum divided by the total weight.
/// </summary>
/// <remarks>
/// While the window is not full, the average runs over the observations fitted so far. Before
/// the first observation the readout is NaN.
///
/// The value is recomputed from the window on every read, so nothing drifts on long streams. A
/// read costs one pass over the window.
///
/// <see cref="Merge"/> requires both statistics to share one window size. Otherwise it throws,
/// and <see cref="InexactMerge"/> replays the other's window into this one.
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
    /// Creates a weighted moving average.
    /// </summary>
    /// <param name="windowSize">The window: the number of most recent observations the average
    /// runs over. Must be at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when
    /// <paramref name="windowSize"/> is below 1.</exception>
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
    /// Gets the observations in the window, oldest first.
    /// </summary>
    public IEnumerable<double> Window => CopyWindow();

    /// <inheritdoc/>
    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the weighted average of the window, or <see cref="double.NaN"/> when nothing has
    /// been fitted yet. The newest observation carries the largest weight.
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
    /// Only the last <c>window</c> copies of the value can sit in the window, so the weighted
    /// fit writes at most <c>window</c> copies and jumps the count.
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
    /// Same window: the merge replays the other statistic's window, oldest first, through
    /// this statistic's ring. The result reads like a single statistic fitted with both
    /// streams, and Nobs adds exactly.
    ///
    /// Different window: the merge throws and leaves this statistic unchanged. Use
    /// <see cref="InexactMerge"/> for that case.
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
    /// Same window: this method merges exactly like <see cref="Merge"/>.
    ///
    /// Different windows: the replay puts the other statistic's window after this one's and
    /// keeps the newest observations up to this statistic's window size. The result is exact
    /// when the other's window is at least as wide as this one's. Otherwise the other never
    /// kept the older part of its stream, and the readout approximates that tail. Nobs adds
    /// exactly either way.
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
    /// Recomputes the ramp-weighted average over the ring, oldest to newest.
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
