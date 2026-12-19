using System;
using System.Collections;
using System.Collections.Generic;
// ReSharper disable CompareOfFloatsByEqualityOperator

namespace RunningStatistics;

/// <summary>
/// A histogram that caps its bin count. A fit puts an observation in a bin of its own;
/// when the bins pass the cap, the two closest bins merge into one. Memory therefore
/// stays bounded however long the stream is, and the bins that survive sit where the
/// data is densest.
/// </summary>
/// <remarks>
/// The bins stay sorted by center, the bin count never passes the cap, and the bin
/// counts add up to <see cref="Nobs" />. <see cref="Min" /> and <see cref="Max" /> are
/// exact for the stream. The readouts that read the bins approximate the stream.
///
/// <see cref="Merge" /> keeps every bin of both histograms and throws when the union
/// would pass the cap. <see cref="InexactMerge" /> handles that case by replaying the
/// source's bins through this histogram's own merge rule.
/// </remarks>
public sealed class BoundedHistogram : RunningStatisticBase<double, BoundedHistogram>, IEnumerable<BoundedHistogram.Bin>
{
    private readonly List<Bin> _bins;
    private readonly Extrema _extrema;
    private readonly int _maxBins;
    private long _nobs;

    /// <summary>
    /// Creates an empty histogram.
    /// </summary>
    /// <param name="maxBins">The most bins the histogram may hold. A larger cap keeps
    /// more detail but costs more per fit. Must be at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxBins"/>
    /// is below 1.</exception>
    public BoundedHistogram(int maxBins = 1000)
    {
        if (maxBins < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxBins), maxBins, "The bin cap must be >= 1.");
        }

        _maxBins = maxBins;
        _bins = [];
        _extrema = new Extrema();
    }

    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the most bins the histogram holds at once.
    /// </summary>
    public int MaxBins => _maxBins;

    /// <summary>
    /// Gets the number of bins held now. The count grows until it reaches the cap.
    /// </summary>
    public int NumBins => _bins.Count;

    /// <summary>
    /// Gets the bins in ascending center order. The list is live, so a later fit can
    /// change what a caller still holds.
    /// </summary>
    public IEnumerable<Bin> Bins => _bins;

    /// <summary>
    /// Gets the bin edges: the midpoints between neighboring centers, with the outermost
    /// centers closing the ends. The readout is fresh on every call.
    /// </summary>
    public double[] Edges => ComputeEdges();

    /// <summary>
    /// Gets the smallest observation fitted. The value is exact for the stream. It is
    /// NaN while nothing was fitted.
    /// </summary>
    public double Min => _extrema.Min;

    /// <summary>
    /// Gets the largest observation fitted. The value is exact for the stream. It is
    /// NaN while nothing was fitted.
    /// </summary>
    public double Max => _extrema.Max;

    /// <summary>
    /// Gets the mean of the bins, weighting each center by its count. The value
    /// approximates the stream's mean. It is NaN while nothing was fitted.
    /// </summary>
    public double Mean => ComputeMean();

    /// <summary>
    /// Gets the median of the bins, the 0.5 quantile. The value approximates the
    /// stream's median.
    /// </summary>
    public double Median => Quantile(0.5);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is NaN or infinity.
    /// </exception>
    public override void Fit(double value)
    {
        Require.Finite(value);
        UncheckedFit(value, 1);
    }

    /// <summary>
    /// Fits every observation in a batch, applying the cap rule as each observation
    /// arrives. The whole batch is validated before any observation changes this
    /// histogram, so an invalid observation leaves the state exactly as it was.
    /// </summary>
    /// <param name="values">The observations to fit.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="values"/> is
    /// null.</exception>
    /// <exception cref="ArgumentException">Thrown when one of the observations is NaN or
    /// infinity.</exception>
    public override void Fit(IEnumerable<double> values)
    {
        Require.NotNull(values, nameof(values));

        // Materialize once so a one-shot iterable can be validated in full before the
        // receiver changes.
        var batch = new List<double>(values);
        foreach (var value in batch)
        {
            Require.Finite(value);
        }

        foreach (var value in batch)
        {
            UncheckedFit(value);
        }
    }

    /// <summary>
    /// Fits every weighted observation in a batch, applying the cap rule as each pair
    /// arrives. The whole batch is validated before any pair changes this histogram,
    /// so an invalid pair leaves the state exactly as it was.
    /// </summary>
    /// <param name="keyValuePairs">The observation and count pairs to fit.</param>
    /// <exception cref="ArgumentNullException">Thrown when
    /// <paramref name="keyValuePairs"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when one of the observations is NaN or
    /// infinity.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when one of the counts is
    /// negative.</exception>
    public override void Fit(IEnumerable<KeyValuePair<double, long>> keyValuePairs)
    {
        Require.NotNull(keyValuePairs, nameof(keyValuePairs));

        // Materialize once so a one-shot iterable can be validated in full before the
        // receiver changes.
        var batch = new List<KeyValuePair<double, long>>(keyValuePairs);
        foreach (var (value, count) in batch)
        {
            Require.Finite(value);
            Require.NonNegative(count);
        }

        foreach (var (value, count) in batch)
        {
            UncheckedFit(value, count);
        }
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
    /// A weighted fit adds one bin holding the whole count, or adds the count to the bin
    /// already at the value. It agrees with the same number of single fits on the mass
    /// and the extremes. The bin sets can differ by one merge when the cap is crossed.
    /// </remarks>
    public override void UncheckedFit(double value, long count)
    {
        // A zero count is no observation: without this guard the insert below would
        // create a zero-count bin and could merge a pair for it.
        if (count == 0) return;

        checked { _nobs += count; }

        _extrema.UncheckedFit(value, count);

        InsertOrIncrement(value, count);

        // One insert can pass the cap by at most one bin, so one merge step is enough.
        if (_bins.Count > _maxBins) MergeClosestPair();
    }

    /// <summary>
    /// Puts the count at the center: an existing bin at the value is incremented, and
    /// otherwise a new bin goes in at its sorted place.
    /// </summary>
    private void InsertOrIncrement(double center, long count)
    {
        var low = 0;
        var high = _bins.Count;
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (_bins[mid].Center < center)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        if (low < _bins.Count && _bins[low].Center == center)
        {
            _bins[low].Increment(count);
            return;
        }

        _bins.Insert(low, new Bin(center, count));
    }

    /// <summary>
    /// Merges the closest neighboring pair of bins. The scan walks the sorted centers
    /// and keeps the first strictly smallest gap, so a tie merges the leftmost pair.
    /// </summary>
    private void MergeClosestPair()
    {
        var bestGap = double.PositiveInfinity;
        var best = -1;
        for (var i = 0; i < _bins.Count - 1; i++)
        {
            // Strictly: the first smallest gap wins, pinning ties to the left.
            var gap = _bins[i + 1].Center - _bins[i].Center;
            if (gap < bestGap)
            {
                bestGap = gap;
                best = i;
            }
        }

        // Only the callers that proved the bin count above one run this method, so a
        // pair always exists.
        var left = _bins[best];
        var right = _bins[best + 1];
        var total = left.Nobs + right.Nobs;

        // (left.Center * left.Nobs + right.Center * right.Nobs) / total, written as the
        // convex combination left.Center * (1 - t) + right.Center * t. The product of a
        // center and a raw count could overflow at extreme magnitudes, but each term of
        // a convex combination is bounded by the extreme centers, so the update stays
        // finite for any finite inputs.
        var t = (double)right.Nobs / (double)total;
        left.MergeInto(left.Center * (1.0 - t) + right.Center * t, total);
        _bins.RemoveAt(best + 1);
    }

    /// <summary>
    /// Checks whether the exact <see cref="Merge" /> would apply: the two histograms
    /// share a cap and the union of their bin claims still fits under it.
    /// </summary>
    private bool CanMergeExactly(BoundedHistogram other)
    {
        if (_maxBins != other._maxBins) return false;

        // Two-pointer walk over the sorted centers, counting distinct ones: a center
        // present in both histograms carries one merged bin, not two.
        var union = 0;
        var i = 0;
        var j = 0;
        while (i < _bins.Count && j < other._bins.Count)
        {
            if (_bins[i].Center == other._bins[j].Center)
            {
                i++;
                j++;
            }
            else if (_bins[i].Center < other._bins[j].Center)
            {
                i++;
            }
            else
            {
                j++;
            }

            union++;
        }

        union += _bins.Count - i + other._bins.Count - j;
        return union <= _maxBins;
    }

    public override void Reset()
    {
        _nobs = 0;
        _bins.Clear();
        _extrema.Reset();
    }

    public override BoundedHistogram CloneEmpty() => new(_maxBins);

    /// <summary>
    /// Merges another bounded histogram into this histogram, keeping every bin of both.
    /// </summary>
    /// <param name="boundedHistogram">The other histogram to merge in. It must share
    /// this histogram's cap.</param>
    /// <remarks>
    /// The merge combines bins at matching centers. When the union still fits under the
    /// shared cap, the result is exact: no bin is lost, and the merge is order-independent.
    ///
    /// When the union would pass the cap, the merge throws and leaves this histogram
    /// unchanged. Use <see cref="InexactMerge" /> to combine histograms whose bins do
    /// not fit together.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when the other histogram has a
    /// different cap, or when the union of the two bin sets would pass the cap. This
    /// histogram keeps its state when the merge throws.</exception>
    public override void Merge(BoundedHistogram boundedHistogram)
    {
        if (!CanMergeExactly(boundedHistogram))
        {
            var detail = _maxBins != boundedHistogram._maxBins
                ? $"The caps differ: this histogram holds {_maxBins} bins at most and the other {boundedHistogram.MaxBins}."
                : $"The union of the two bin sets would pass the cap of {_maxBins} bins.";
            throw new ArgumentException(
                "The two BoundedHistogram objects must share a cap and their bin claims must fit under it. " +
                "Use InexactMerge to merge claims that do not fit. " + detail,
                nameof(boundedHistogram));
        }

        if (boundedHistogram._nobs == 0) return;

        checked { _nobs += boundedHistogram._nobs; }
        _extrema.Merge(boundedHistogram._extrema);

        RebuildUnion(boundedHistogram);
    }

    /// <summary>
    /// Merges another bounded histogram into this histogram, replaying the source's bins
    /// through this histogram's closest-pair rule when the two bin sets cannot merge
    /// exactly.
    /// </summary>
    /// <param name="boundedHistogram">The other histogram to merge in. It may have
    /// any cap; this histogram's own cap governs the result.</param>
    /// <remarks>
    /// Bins that fit together merge exactly, like <see cref="Merge" />.
    ///
    /// Bins that do not fit are replayed one at a time: each source bin stands for its
    /// count at its center, and this histogram merges as the cap requires.
    ///
    /// The observation count, the sum of bin counts, and both extremes stay exact. Which
    /// observations sit in which bin is approximate, and the result can depend on the
    /// order of the merge.
    /// </remarks>
    public void InexactMerge(BoundedHistogram boundedHistogram)
    {
        if (CanMergeExactly(boundedHistogram))
        {
            Merge(boundedHistogram);
            return;
        }

        checked { _nobs += boundedHistogram._nobs; }
        _extrema.Merge(boundedHistogram._extrema);

        for (var j = 0; j < boundedHistogram._bins.Count; j++)
        {
            var bin = boundedHistogram._bins[j];
            InsertOrIncrement(bin.Center, bin.Nobs);

            // Each replayed bin passes the cap by at most one, so one merge step
            // suffices after each insert.
            if (_bins.Count > _maxBins) MergeClosestPair();
        }
    }

    /// <summary>
    /// Replaces this histogram's bins with the union of both bin sets, combining counts
    /// whose centers match. The union always fits under the cap.
    /// </summary>
    private void RebuildUnion(BoundedHistogram other)
    {
        var merged = new List<Bin>(_bins.Count + other._bins.Count);
        var i = 0;
        var j = 0;
        while (i < _bins.Count && j < other._bins.Count)
        {
            var a = _bins[i];
            var b = other._bins[j];
            if (a.Center == b.Center)
            {
                // The receiver keeps ownership of its own bin objects; the other
                // histogram must not have its bins reached through this histogram.
                a.Increment(b.Nobs);
                merged.Add(a);
                i++;
                j++;
            }
            else if (a.Center < b.Center)
            {
                merged.Add(a);
                i++;
            }
            else
            {
                merged.Add(new Bin(b.Center, b.Nobs));
                j++;
            }
        }

        while (i < _bins.Count)
        {
            merged.Add(_bins[i]);
            i++;
        }

        while (j < other._bins.Count)
        {
            merged.Add(new Bin(other._bins[j].Center, other._bins[j].Nobs));
            j++;
        }

        _bins.Clear();
        foreach (var bin in merged)
        {
            _bins.Add(bin);
        }
    }

    /// <summary>
    /// Finds the pth quantile of the bins. Each bin's count sits at its center, and the
    /// quantile interpolates between neighboring centers.
    /// </summary>
    /// <remarks>
    /// The estimate is approximate, because a bin's count stands at one center. The
    /// readout is NaN while nothing was fitted.
    /// </remarks>
    /// <param name="p">The probability for which to find the quantile. It must lie in
    /// [0, 1].</param>
    /// <returns>The pth quantile of the bins, or NaN when the histogram holds no
    /// observations.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="p"/>
    /// is not a valid probability.</exception>
    public double Quantile(double p)
    {
        Require.ValidProbability(p);

        if (_nobs == 0)
        {
            return double.NaN;
        }

        var target = p * (double)_nobs;
        var cumulative = 0L;
        var previousMid = 0.0;
        for (var i = 0; i < _bins.Count; i++)
        {
            var mid = cumulative + _bins[i].Nobs / 2.0;
            if (target <= mid)
            {
                if (i == 0) return _bins[0].Center;

                // The window between two consecutive centers both hold mass, so the
                // fraction below is in [0, 1] and the blend is well defined.
                return Utils.Smooth(_bins[i - 1].Center, _bins[i].Center, (target - previousMid) / (mid - previousMid));
            }

            cumulative += _bins[i].Nobs;
            previousMid = mid;
        }

        // A quantile past the last center's cumulative midpoint reads the last center.
        return _bins[_bins.Count - 1].Center;
    }

    /// <summary>
    /// Gets the fraction of the bins' mass whose center is at or below a value.
    /// </summary>
    /// <remarks>
    /// The estimate is approximate, like the other bin readouts. The readout is NaN while
    /// nothing was fitted.
    /// </remarks>
    /// <param name="x">The value for which to compute the CDF.</param>
    /// <returns>The fraction of the bins' mass at or below <paramref name="x"/>, or
    /// NaN when the histogram holds no observations.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="x"/> is NaN.</exception>
    public double Cdf(double x)
    {
        Require.NotNaN(x);

        if (_nobs == 0)
        {
            return double.NaN;
        }

        // Upper bound: the number of bins whose center is at or below x.
        var low = 0;
        var high = _bins.Count;
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (_bins[mid].Center <= x)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        var mass = 0L;
        for (var i = 0; i < low; i++)
        {
            mass += _bins[i].Nobs;
        }

        return (double)mass / (double)_nobs;
    }

    /// <summary>
    /// Builds the edges array: each interior edge sits halfway between its neighboring
    /// centers, and the two outermost centers close the ends.
    /// </summary>
    private double[] ComputeEdges()
    {
        if (_bins.Count == 0)
        {
            return new double[0];
        }

        var edges = new double[_bins.Count + 1];
        edges[0] = _bins[0].Center;
        for (var i = 1; i < _bins.Count; i++)
        {
            edges[i] = _bins[i - 1].Center * 0.5 + _bins[i].Center * 0.5;
        }

        edges[_bins.Count] = _bins[_bins.Count - 1].Center;
        return edges;
    }

    /// <summary>
    /// Computes the mean of the bins, weighting each center by its count.
    /// </summary>
    private double ComputeMean()
    {
        if (_nobs == 0)
        {
            return double.NaN;
        }

        var total = (double)_nobs;
        var mean = 0.0;
        for (var i = 0; i < _bins.Count; i++)
        {
            mean += _bins[i].Center * ((double)_bins[i].Nobs / total);
        }

        return mean;
    }

    public IEnumerator<Bin> GetEnumerator() => _bins.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => base.ToString() + $" | NumBins={NumBins}, MaxBins={MaxBins}";


    /// <summary>
    /// A bin in a bounded histogram: a center and the count of observations at it.
    /// </summary>
    public sealed class Bin : IEquatable<Bin>
    {
        internal Bin(double center, long count)
        {
            Center = center;
            Nobs = count;
        }

        /// <summary>
        /// Gets the center of the bin. A merge moves it to the count-weighted average of
        /// the merged centers.
        /// </summary>
        public double Center { get; private set; }

        /// <summary>
        /// Gets the number of observations in the bin.
        /// </summary>
        public long Nobs { get; private set; }

        /// <summary>
        /// Adds the given count to the bin's count.
        /// </summary>
        /// <param name="count">The count to add.</param>
        internal void Increment(long count)
        {
            Nobs += count;
        }

        /// <summary>
        /// Moves the bin to a new center and count in one merge step.
        /// </summary>
        internal void MergeInto(double newCenter, long newCount)
        {
            Center = newCenter;
            Nobs = newCount;
        }

        /// <summary>
        /// Two bins are equal when they sit at the same center. The count is not part of
        /// the identity.
        /// </summary>
        public bool Equals(Bin? other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return Center == other.Center;
        }

        public override bool Equals(object? obj)
        {
            return ReferenceEquals(this, obj) || obj is Bin other && Equals(other);
        }

        public override int GetHashCode() => Center.GetHashCode();

        public static bool operator ==(Bin? left, Bin? right) => Equals(left, right);

        public static bool operator !=(Bin? left, Bin? right) => !Equals(left, right);

        public override string ToString() => $"Bin(Nobs={Nobs:N0}) | Center={Center}";
    }
}
