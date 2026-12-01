using System;
using System.Collections;
using System.Collections.Generic;
// ReSharper disable CompareOfFloatsByEqualityOperator

namespace RunningStatistics;

/// <summary>
/// <para>
/// A histogram whose bin count never passes a cap. Every bin holds a center and a count.
/// A <see cref="Fit(double)" /> puts the observation in a bin of its own at that value;
/// whenever the bins pass the cap, the two closest ones merge into a single bin whose
/// center is the count-weighted average of the two centers and whose count is their sum.
/// Merging the closest pair crushes the densest part of the distribution first, so the
/// bins that survive trace the shape where the data is thickest. Memory is bounded by
/// the cap however long the stream is.
/// </para>
/// <para>
/// This is the merge-based adaptive histogram family: OnlineStats.jl's <c>KHist</c>,
/// after Ben-Haim's "A theory and an algorithm for adaptive histogramming"
/// (<see href="https://www.jmlr.org/papers/volume11/ben-haim10a/ben-haim10a.pdf">
/// https://www.jmlr.org/papers/volume11/ben-haim10a/ben-haim10a.pdf</see>). Three
/// choices differ from Julia's <c>KHist</c>, and each one is documented below. Julia
/// never lets the extreme bins merge, pinning the stream's minimum and maximum as bin
/// centers; here the closest pair is the closest pair wherever it sits, so a cap of
/// one is legal, and the true extremes are instead tracked exactly, apart from the bins.
/// Julia inserts a duplicate bin when a value repeats and lets a zero-gap merge fold it
/// in once the cap passes; here a repeated value increments the bin already sitting
/// there, the canonical form of the same bin set. Julia requires a cap above two;
/// this class requires at least one.
/// </para>
/// <para>
/// The merge rule is fully deterministic: the scan walks the centers in ascending order
/// and keeps the first pair with a strictly smallest gap, so a tie merges the leftmost
/// pair.
/// </para>
/// </summary>
/// <remarks>
/// <para>
/// The guarantees that hold after every route, fit, weighted fit, batch, merge or reset:
/// the bins are sorted by strictly increasing centers; the bin count never passes the
/// cap; and the counts add to the observation count exactly, so mass is conserved even
/// though observations are moved through merges. The <see cref="Min" /> and
/// <see cref="Max" /> readouts are exact for the stream: an <c>Extrema</c> tracks them
/// apart from the bins, so merging bins cannot move the extremes. The readouts that
/// read the bins — <see cref="Mean" />, <see cref="Median" />,
/// <see cref="Quantile(double)" /> and <see cref="Cdf(double)" /> — are approximate,
/// because the bins themselves approximate the stream.
/// </para>
/// <para>
/// <see cref="Merge" /> stays exact inside the class's two-step policy. Each bin of
/// each sketch is a claim, "this many observations sit at this center"; the merge
/// unions those claims, and when the union still fits under the cap the result is
/// exact and order-independent, associative and commutative on the pairs it accepts.
/// When the union would pass the cap, an exact merge cannot keep every claim, so the
/// merge throws and leaves this histogram alone; a caller who wants the approximation
/// opts in with <see cref="InexactMerge" />. That method replays the source's bins
/// through this histogram's own closest-pair rule. The merged sketch then conserves
/// mass exactly, keeps its counts, extremes and cap honest, and treats every source
/// bin's count as sitting at that bin's center. Which bins survive depends on the
/// replay order, so the bin-level result is order-dependent; the count and mass
/// identities are not.
/// </para>
/// </remarks>
public sealed class BoundedHistogram : RunningStatisticBase<double, BoundedHistogram>, IEnumerable<BoundedHistogram.Bin>
{
    private readonly List<Bin> _bins;
    private readonly Extrema _extrema;
    private readonly int _maxBins;
    private long _nobs;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoundedHistogram"/> class.
    /// </summary>
    /// <param name="maxBins">The most bins the histogram may hold. The default 1000
    /// matches OnlineStats.jl's default cap. A larger cap keeps more shape but costs
    /// more per merge: past the cap every fitted observation scans all the gaps once
    /// to find the closest pair.</param>
    ///
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxBins"/>
    /// is below 1. A cap of zero would keep no bin for the first observation.</exception>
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
    /// Gets the bin cap: the most bins the histogram holds at once.
    /// </summary>
    public int MaxBins => _maxBins;

    /// <summary>
    /// Gets the number of bins held so far. The count only grows while the histogram
    /// is below its cap; at the cap every further fit trades two bins for one.
    /// </summary>
    public int NumBins => _bins.Count;

    /// <summary>
    /// Gets the bins, in ascending center order. The readout is the live bin list, so
    /// a later fit can move what a caller still holds; the <see cref="Bin"/> type's
    /// <c>Center</c> and <c>Nobs</c> are the pair a bin holds.
    /// </summary>
    public IEnumerable<Bin> Bins => _bins;

    /// <summary>
    /// Gets the bin edges: the boundaries halfway between neighboring centers, with
    /// the outermost centers themselves closing the ends, OnlineStats.jl's convention.
    /// There is one more edge than bins, and the readout is fresh: the centers move on
    /// every merge, so nothing is cached.
    /// </summary>
    public double[] Edges => ComputeEdges();

    /// <summary>
    /// Gets the smallest observation fitted. The value is exact for the stream: an
    /// <see cref="Extrema"/> tracks it apart from the bins, so merging bins cannot
    /// move it. The readout is NaN while nothing was fitted.
    /// </summary>
    public double Min => _extrema.Min;

    /// <summary>
    /// Gets the largest observation fitted. The value is exact for the stream, the
    /// same way <see cref="Min" /> is.
    /// </summary>
    public double Max => _extrema.Max;

    /// <summary>
    /// Gets the mean of the bins: every bin's center weighted by its count. The value
    /// approximates the stream's mean, because the bins approximate the stream. It is
    /// NaN while nothing was fitted.
    /// </summary>
    public double Mean => ComputeMean();

    /// <summary>
    /// Gets the median of the bins, the 0.5 quantile of <see cref="Quantile(double)" />.
    /// The value approximates the stream's median.
    /// </summary>
    public double Median => Quantile(0.5);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is NaN or infinity. A bin center carries
    /// the place its count sits, so an infinite observation would poison the merge
    /// arithmetic; only finite observations are data.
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
    /// <remarks>
    /// The weighted route adds one bin holding the whole count — or adds the count to
    /// the bin already sitting at the value — where the same number of single fits
    /// would merge the closest pair after every unit. The two routes agree exactly on
    /// the stream's mass and extremes; their bin sets can differ by one merge decision
    /// when the cap is crossed mid-count, and match bitwise while they stay below the
    /// cap.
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
        // Upper-bound search for the first bin at or above the center. The centers
        // stay strictly increasing because duplicates are folded in rather than
        // inserted, so the window halves well.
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
    /// Merges another bounded histogram into this histogram, keeping every bin claim
    /// of both sketches.
    /// </summary>
    /// <param name="boundedHistogram">The other histogram to merge in. It must share
    /// this histogram's cap.</param>
    /// <remarks>
    /// Each bin of each sketch claims "this many observations sit at this center". The
    /// merge unions those claims, combining counts whose centers match. When the union
    /// still fits under the shared cap, the result is exact at the sketch level: no
    /// claim is lost, mass and counts stay exact, and the merge is associative and
    /// commutative on the pairs it accepts, bitwise independent of order.
    ///
    /// When the union would pass the cap, an exact merge cannot keep every claim, so
    /// the merge throws and leaves this histogram unchanged — the house policy that an
    /// incompatible merge is an error, not a silent approximation. A caller who wants
    /// to combine histograms whose claims do not fit together should use
    /// <see cref="InexactMerge" /> instead, which replays the source's bins through
    /// this histogram's closest-pair rule.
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
    /// Merges another bounded histogram into this histogram, replaying the source's
    /// bins through this histogram's closest-pair rule when the two bin sets cannot
    /// merge exactly.
    /// </summary>
    /// <param name="boundedHistogram">The other histogram to merge in. It may have
    /// any cap; this histogram's own cap governs the merged sketch.</param>
    /// <remarks>
    /// Claims that fit together: the method merges exactly like
    /// <see cref="Merge" />, so an exact pair pays nothing for the approximation.
    ///
    /// Claims that do not: each source bin stands for its count at its center, the
    /// place the source sketch believed those observations to sit. The replay inserts
    /// those weighted bins one at a time and runs this histogram's merge step
    /// whenever the cap passes, so the merged sketch honors this histogram's own
    /// closest-pair rule throughout.
    ///
    /// What stays exact: the observation count, the sum of bin counts, and the
    /// minimum and maximum of both streams.
    ///
    /// What is approximate: which observations sit in which bin. A source bin's count
    /// sits at that bin's center even when the observations behind it were spread
    /// around it, and the replay's merge decisions depend on the replay order, so
    /// merging A into B and B into A can leave different bin sets. The count and
    /// mass identities hold in both directions.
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
    /// Replaces this histogram's bins with the union of both bin sets, combining the
    /// counts whose centers match. The merge is only reached when the union fits
    /// under the cap, so no bin is dropped.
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
    /// Finds the pth quantile of the bins. Each bin's count sits at its center, and
    /// the quantile interpolates linearly between neighboring centers so the mass
    /// fraction at a center reads at that center's cumulative midpoint, the same
    /// convention a sample CDF uses.
    /// </summary>
    /// <remarks>
    /// The estimate is approximate: a bin's count stands at one center, not at the
    /// observations behind it. The readout is NaN while nothing was fitted.
    /// </remarks>
    /// <param name="p">The probability for which to find the quantile. The value must
    /// lie in the interval [0, 1].</param>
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
    /// The probability that an observation of the stream sits at or below the given
    /// value: the fraction of the bins' mass whose center is at or below it.
    /// </summary>
    /// <remarks>
    /// The estimate is approximate for the same reason the other bin readouts are. The
    /// readout is NaN while nothing was fitted. An infinite query is fine: a value at
    /// or below every center answers 1, above them 0.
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
    /// Builds the edges array: the two outermost centers close the ends and each
    /// interior edge sits halfway between its neighboring centers. The halves are
    /// computed before the sum so the readout cannot overflow on extreme centers.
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
    /// Weights each center by its own count before adding: every term is a convex
    /// scaling of a center, so no term can exceed the extreme centers and the sum
    /// cannot overflow on finite data.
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
    /// Represents a bin in a bounded histogram: a center holding a count.
    /// </summary>
    public sealed class Bin : IEquatable<Bin>
    {
        internal Bin(double center, long count)
        {
            Center = center;
            Nobs = count;
        }

        /// <summary>
        /// Gets the center of the bin: the place the bin's count sits. Merges move it
        /// to the count-weighted average of the merged centers.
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
        /// Moves the bin to a new center and count in one merge step: the merged
        /// center is the count-weighted average of the two centers, and the merged
        /// count is their sum. Only merge steps inside the class run this, and their
        /// callers hold the counts that made the sum fit, so no count check is needed.
        /// </summary>
        internal void MergeInto(double newCenter, long newCount)
        {
            Center = newCenter;
            Nobs = newCount;
        }

        /// <summary>
        /// Bins are equal when they sit at the same center: the count is state, not
        /// structure, the same way a fixed <see cref="Histogram"/> bin is equal to
        /// another bin of the same bounds whatever each bin holds.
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
