using System;
using System.Collections;
using System.Collections.Generic;
// ReSharper disable CompareOfFloatsByEqualityOperator

namespace RunningStatistics;

/// <summary>
/// <para>
/// A fixed-width histogram whose edges grow outward as data arrives. The constructor gives
/// the starting edges; their spacing is the bin width, and that width never changes. When
/// an observation falls outside the current edges, the class adds whole bins on that
/// side until the observation fits inside them. Nothing is ever counted out of bounds:
/// every finite observation ends in some bin.
/// </para>
/// <para>
/// This follows the shape of OnlineStats.jl's <c>ExpandingHist</c> — expand the edges to
/// cover the stream, never drop observations — but not its doubling rule. Julia's
/// <c>ExpandingHist</c> keeps the bin count fixed and doubles the span toward the new
/// point, merging adjacent bins so their widths double with it. Here the width is the
/// invariant: bins are added instead of merged, so a bin read from the sketch always
/// means "[low, low + width)". That is the fixed-width expanding binning the issue
/// asks for, and it is what makes merges of aligned grids exact cell for cell.
/// </para>
/// <para>
/// A value sits in the cell whose index is the floor of <c>(value - origin) / width</c>,
/// with <c>origin</c> the constructor's lowest edge: bins are left-closed, <c>[a, b)</c>,
/// and the rightmost bin closes on the outside, <c>[c, d]</c>. A value exactly on the
/// current outer edge stays in the outer bin instead of opening a new one, the same
/// convention <c>ExpandingHist</c>'s <c>binindex</c> answers with <c>left = true</c>
/// and <c>closed = true</c>.
/// </para>
/// </summary>
/// <remarks>
/// <para>
/// <b>Memory hazard.</b> The state is one bin per cell the stream's range covers, so it
/// grows with the data, like <see cref="CountMap" /> grows with unique values. A stream
/// spanning a huge range at a small width would allocate astronomically many bins — for
/// instance observations at -1e-5 and 1e300 with width 1. The class guards this with a
/// bin cap: by default a sketch holds at most 100,000 bins, and expansion past the cap
/// throws and leaves the sketch exactly alone. The cap is the chosen guard policy (throw,
/// not degrade), because there is no honest way to approximate a fixed-width grid you
/// cannot afford: dropping bins would silently lose mass, and widening bins would break
/// the width invariant the merge contract relies on. Callers who understand the hazard
/// can raise the cap in the constructor; the hazard fact in the test project shows the
/// guard refusing such a stream.
/// </para>
/// <para>
/// The guarantees that hold after every route, fit, weighted fit, batch, merge, reset or
/// clone: <see cref="Width" /> is the spacing of every neighbouring edge pair forever;
/// the live cells are a contiguous run of the grid, so no gap inside the edges is ever
/// open; the bin counts add to <see cref="Nobs" /> exactly, on every route; and the
/// expansion is minimal, the edges cover exactly the cells the observations fell in.
/// </para>
/// <para>
/// <see cref="Merge" /> is exact when the two grids are congruent: equal width and equal
/// anchor origin, both bitwise, which puts their cells in one shared lattice. The merge
/// then anchors each cell by its grid index and adds counts cell for cell, so it is
/// associative and commutative, bitwise, and the merged edges span the union range. When
/// the grids are not congruent — a different width, a different anchor, or a union span
/// the cap cannot hold — an exact merge cannot keep every cell, so the merge throws and
/// leaves this histogram alone; that is the house policy that an incompatible merge is
/// an error, not a silent approximation. A caller who wants to combine mismatched grids
/// opts in with <see cref="InexactMerge" />, which replays the source's cells at their
/// midpoints. What stays exact there is the observation count, the sum of bin counts,
/// and the fact that the merged edges cover both ranges; which observations sit in which
/// bin is approximate, because a whole cell's count stands at that cell's midpoint.
/// </para>
/// </remarks>
public sealed class ExpandingHistogram : RunningStatisticBase<double, ExpandingHistogram>, IEnumerable<ExpandingHistogram.Bin>
{
    private readonly List<double> _initialEdges;
    private readonly double _origin;
    private readonly double _width;
    private readonly int _maxBins;

    private long _nobs;

    // The live cells are a contiguous run of the grid: cell k covers
    // origin + k * width <= x < origin + (k + 1) * width. _first is the grid
    // index of the lowest live cell, and _counts holds the run starting there.
    // Indices are long so drift far from the anchor cannot overflow them;
    // the run itself never passes _maxBins, so it always fits an array.
    private int _numBins;
    private long _firstIndex;
    private long[] _counts;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpandingHistogram"/> class.
    /// </summary>
    /// <param name="edges">The starting edges, at least 2, finite, in strictly
    /// monotonically increasing order, evenly spaced. The spacing of the first pair is
    /// the bin width; every later gap must equal it, because this class keeps one
    /// fixed-width grid forever.</param>
    ///
    /// <param name="maxBins">The most bins the histogram may ever hold. Expansion past
    /// the cap throws and leaves the histogram alone; see the memory-hazard note. The
    /// default 100,000 is the house guard policy for this class.</param>
    ///
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the constructor receives
    /// fewer than 2 edges, or when <paramref name="maxBins"/> is below the starting bin
    /// count.</exception>
    ///
    /// <exception cref="ArgumentException">Thrown when an edge value is NaN or infinite,
    /// when the edges are not strictly monotonically increasing, when they are not evenly
    /// spaced, or when <paramref name="maxBins"/> is below 2 (no grid to start on).</exception>
    ///
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="edges"/> is null.</exception>
    public ExpandingHistogram(IEnumerable<double> edges, int maxBins = 100_000)
    {
        Require.NotNull(edges, nameof(edges));
        _initialEdges = [..edges];

        if (_initialEdges.Count < 2)
        {
            throw new ArgumentOutOfRangeException(
                nameof(edges), _initialEdges.Count, "At least 2 edges are required to define expanding histogram bins.");
        }

        for (var i = 0; i < _initialEdges.Count; i++)
        {
            if (double.IsNaN(_initialEdges[i]))
            {
                throw new ArgumentException(
                    $"Edge values must be finite. Got NaN at index {i}.",
                    nameof(edges));
            }

            if (double.IsInfinity(_initialEdges[i]))
            {
                throw new ArgumentException(
                    $"Edge values must be finite. Got an infinite edge at index {i}.",
                    nameof(edges));
            }
        }

        for (var i = 1; i < _initialEdges.Count; i++)
        {
            if (_initialEdges[i - 1] >= _initialEdges[i])
            {
                throw new ArgumentException(
                    "Edges must be strictly monotonically increasing. " +
                    $"Edge {_initialEdges[i - 1]} at index {i - 1} is not less than edge {_initialEdges[i]} at index {i}.",
                    nameof(edges));
            }
        }

        _width = _initialEdges[1] - _initialEdges[0];
        for (var i = 2; i < _initialEdges.Count; i++)
        {
            if (_initialEdges[i] - _initialEdges[i - 1] != _width)
            {
                throw new ArgumentException(
                    "Edges must be evenly spaced: this histogram keeps one fixed-width grid, " +
                    $"so every gap must equal the first gap {_width}. Got gap {_initialEdges[i] - _initialEdges[i - 1]} at index {i}.",
                    nameof(edges));
            }
        }

        if (maxBins < 2)
        {
            throw new ArgumentException(
                "The bin cap must be at least 2 so a grid of at least one bin can exist.",
                nameof(maxBins));
        }

        if (maxBins < _initialEdges.Count - 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxBins), maxBins,
                $"The bin cap must be at least the starting bin count, which is {_initialEdges.Count - 1}.");
        }

        _maxBins = maxBins;
        _origin = _initialEdges[0];
        _firstIndex = 0;
        _numBins = _initialEdges.Count - 1;
        _counts = new long[_numBins];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpandingHistogram"/> class on a grid
    /// of <paramref name="initialBins"/> bins of <paramref name="width"/> centered on
    /// zero, the width/initial-count convenience form. With an even bin count the grid
    /// spans [-initialBins/2 * width, initialBins/2 * width).
    /// </summary>
    /// <param name="initialBins">The number of bins to start with. Must be at least 2.</param>
    ///
    /// <param name="width">The fixed bin width. Must be finite and positive.</param>
    ///
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="initialBins"/>
    /// is below 2.</exception>
    ///
    /// <exception cref="ArgumentException">Thrown when <paramref name="width"/> is not a
    /// positive finite number.</exception>
    public ExpandingHistogram(int initialBins, double width = 1.0)
    {
        if (initialBins < 2)
        {
            throw new ArgumentOutOfRangeException(
                nameof(initialBins), initialBins, "At least 2 bins are required to start an expanding grid.");
        }

        // A grid cell must be a real interval: the width has to be a positive finite
        // number, so the cell edges stay distinct and finite.
        if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
        {
            throw new ArgumentException(
                "The bin width must be a positive finite number.",
                nameof(width));
        }

        // The half-width offsets build the anchor the grid needs: multiplying by the
        // width exactly keeps the initial edges a uniform lattice of the stored width.
        _initialEdges = [];
        for (var i = 0; i <= initialBins; i++)
        {
            _initialEdges.Add((i - initialBins / 2.0) * width);
        }

        _width = width;
        _origin = _initialEdges[0];
        _maxBins = 100_000;
        _firstIndex = 0;
        _numBins = initialBins;
        _counts = new long[_numBins];
    }

    /// <summary>
    /// Gets the fixed bin width: the spacing of every neighbouring edge pair, forever.
    /// </summary>
    public double Width => _width;

    /// <summary>
    /// Gets the bin cap: the most bins the histogram may ever hold before expansion
    /// throws.
    /// </summary>
    public int MaxBins => _maxBins;

    /// <summary>
    /// Gets the current number of bins. It starts at the constructor's bin count and
    /// only grows, by the bins needed to cover the new observation, never more.
    /// </summary>
    public int NumBins => _numBins;

    /// <summary>
    /// Gets the current edges: one more than the bins, still one fixed-width grid, with
    /// no open gap inside them.
    /// </summary>
    public IEnumerable<double> Edges => ComputeEdges();

    /// <summary>
    /// Gets the current bins, from the lowest cell up. The readout wraps the live cells
    /// in fresh <see cref="Bin"/> objects; the histogram's own state is the grid anchor,
    /// the width and the counts.
    /// </summary>
    public IEnumerable<Bin> Bins => ComputeBins();

    /// <inheritdoc/>
    public override long Nobs => _nobs;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is NaN or infinity. Nothing is counted
    /// out of bounds, so a non-finite observation has no cell to sit in and is a
    /// caller error.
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
    /// Thrown when <paramref name="value"/> is NaN or infinity, or when expansion past
    /// the bin cap would be needed (the histogram keeps its state).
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
    public override void UncheckedFit(double value, long count)
    {
        // A zero count is no observation: without this guard the resolve below would
        // grow the grid for a value that fits nothing.
        if (count == 0) return;

        var cell = ResolveCell(value);
        _counts[cell - _firstIndex] += count;
        checked { _nobs += count; }
    }

    /// <summary>
    /// Finds the grid index of the cell holding the value without changing the live run.
    /// The caller grows the run, or rejects the value, from the index this returns.
    /// </summary>
    private long CellIndex(double value)
    {
        // The grid index of the value. One division rounding can put a value one cell
        // off a grid boundary, so the two snaps below compare against the cell edges
        // themselves and restore the left-closed rule: cell k holds value when
        // EdgeAt(k) <= value < EdgeAt(k + 1). With this configuration the snaps run at
        // most once: the cap check below keeps |index - _firstIndex| <= _maxBins +
        // _numBins, at most about 2e5, and a double division is wrong by at most one
        // ulp, so it cannot land more than one cell off for indices in that range.
        var q = (value - _origin) / _width;

        // Test the hazard on the double BEFORE casting: a double far outside the
        // long range casts to a garbage value, and a garbage index would send the
        // snap loops below wandering through billions of cells. Any q past the
        // widest grid the cap could ever allow is the same refusal the exact
        // check further down would answer, one cast sooner.
        if (q >= (double)_firstIndex + (double)_numBins + (double)_maxBins || q < (double)_firstIndex - (double)_maxBins)
        {
            throw new ArgumentException(
                $"Fitting {value} would grow the grid past the cap of {_maxBins} bins. " +
                "Raise the cap in the constructor, or choose a width that suits the stream's range.",
                nameof(value));
        }

        var k = (long)Math.Floor(q);

        // The rightmost cell is closed on the outside: a value exactly on the outer
        // edge belongs to it instead of opening a new cell, ExpandingHist's
        // binindex(left = true, closed = true) answering the same for its last edge.
        if (k == _firstIndex + _numBins && value == EdgeAt(_firstIndex + _numBins)) return _firstIndex + _numBins - 1;

        while (EdgeAt(k) > value) k--;
        while (EdgeAt(k + 1) <= value) k++;
        return k;
    }

    /// <summary>
    /// Finds the grid index of the cell holding the value, growing the live run of
    /// cells when the value falls outside it. The run is contiguous, so growing means
    /// adding whole cells on one side.
    /// </summary>
    private long ResolveCell(double value)
    {
        var k = CellIndex(value);

        if (k >= _firstIndex && k < _firstIndex + _numBins) return k;

        // The value is outside the live run; the run must grow to cover it. The
        // growth is the memory hazard, so the cap answers before any allocation:
        // a stream whose range at this width needs more cells than the cap throws
        // and leaves the histogram alone.
        var first = Math.Min(_firstIndex, k);
        var last = Math.Max(_firstIndex + _numBins - 1, k);
        var required = last - first + 1;
        if (required > _maxBins)
        {
            throw new ArgumentException(
                $"Fitting {value} would grow the grid to {required} bins, past the cap of {_maxBins}. " +
                "Raise the cap in the constructor, or choose a width that suits the stream's range.",
                nameof(value));
        }

        GrowTo(first, last);
        return k;
    }

    /// <summary>
    /// The left edge of grid cell <paramref name="index"/>, computed from the anchor so
    /// every edge of the grid comes from one lattice: origin + index * width.
    /// </summary>
    private double EdgeAt(long index) => _origin + (double)index * _width;

    /// <summary>
    /// Rebuilds the live run of cells to cover <paramref name="first"/> through
    /// <paramref name="last"/> inclusive, keeping the counts of the cells that stay.
    /// The caller has already proven the span fits under the cap.
    /// </summary>
    private void GrowTo(long first, long last)
    {
        var count = (int)(last - first + 1);

        // Merges of aligned grids usually already cover both runs, so the common
        // request changes nothing; skip the reallocation it would otherwise pay.
        if (first == _firstIndex && count == _numBins) return;

        var grown = new long[count];
        for (var i = 0; i < _numBins; i++)
        {
            grown[_firstIndex + i - first] = _counts[i];
        }

        _counts = grown;
        _firstIndex = first;
        _numBins = count;
    }

    public override void Reset()
    {
        // A reset returns the sketch to the fresh constructor's grid: the width and
        // anchor are fixed structure, the cells and counts are state.
        _nobs = 0;
        _firstIndex = 0;
        _numBins = _initialEdges.Count - 1;
        _counts = new long[_numBins];
    }

    public override ExpandingHistogram CloneEmpty() => new(_initialEdges, _maxBins);

    /// <summary>
    /// Checks whether the exact <see cref="Merge"/> would apply: the two sketches sit on
    /// one grid, and the union of their live cells still fits under this histogram's cap.
    /// </summary>
    private bool CanMergeExactly(ExpandingHistogram other)
    {
        // Congruent grids: the same width and the same anchor origin, both bitwise.
        // Equal anchors on one width put the cells of both sketches on one lattice,
        // so cells line up by their grid index.
        if (_width != other._width || _origin != other._origin) return false;

        var first = Math.Min(_firstIndex, other._firstIndex);
        var last = Math.Max(_firstIndex + _numBins - 1, other._firstIndex + other._numBins - 1);
        return last - first + 1 <= _maxBins;
    }

    /// <summary>
    /// Merges another expanding histogram into this histogram, keeping every cell of
    /// both grids.
    /// </summary>
    /// <param name="expandingHistogram">The other histogram to merge in. Its grid must
    /// be congruent to this histogram's.</param>
    /// <remarks>
    /// Congruent grids — equal width and equal anchor origin, bitwise — share one
    /// lattice, so the merge anchors each cell by its grid index and adds counts cell
    /// for cell. Nothing is approximated: the merged counts add to the two observation
    /// counts exactly, the merged edges span the union range, and the merge is
    /// associative and commutative, bitwise, because cell-level addition of counts is
    /// integer addition.
    ///
    /// When the grids are not congruent — a different width, a different anchor, or a
    /// union span the cap cannot hold — an exact merge cannot keep every cell, so the
    /// merge throws and leaves this histogram alone. That is the house policy that an
    /// incompatible merge is an error, not a silent approximation. A caller who wants to
    /// combine mismatched grids should use <see cref="InexactMerge"/> instead.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when the other histogram's grid is not
    /// congruent to this histogram's, or when the union of the live cells would pass
    /// this histogram's cap. This histogram keeps its state when the merge throws.</exception>
    public override void Merge(ExpandingHistogram expandingHistogram)
    {
        if (!CanMergeExactly(expandingHistogram))
        {
            var detail = _width != expandingHistogram._width || _origin != expandingHistogram._origin
                ? $"The grids differ: this histogram runs width {_width} from anchor {_origin}, the other width {expandingHistogram._width} from anchor {expandingHistogram._origin}."
                : $"The union of the two live cell ranges would pass the cap of {_maxBins} bins.";
            throw new ArgumentException(
                "The two ExpandingHistogram objects must sit on one grid, and their cells must fit under this histogram's cap. " +
                "Use InexactMerge to merge grids that do not align. " + detail,
                nameof(expandingHistogram));
        }

        // The shape check above ran first, so a rejected merge never touched state.
        if (expandingHistogram._nobs == 0) return;

        checked { _nobs += expandingHistogram._nobs; }

        // Expand first: after growing, both runs share the array's coordinates, so the
        // other's cell at its own index lands at index - _firstIndex here.
        var first = Math.Min(_firstIndex, expandingHistogram._firstIndex);
        var last = Math.Max(_firstIndex + _numBins - 1, expandingHistogram._firstIndex + expandingHistogram._numBins - 1);
        GrowTo(first, last);

        for (var j = 0; j < expandingHistogram._numBins; j++)
        {
            _counts[expandingHistogram._firstIndex + j - _firstIndex] += expandingHistogram._counts[j];
        }
    }

    /// <summary>
    /// Merges another expanding histogram into this histogram, approximating the
    /// source's cells at their midpoints when the two grids do not merge exactly.
    /// </summary>
    /// <param name="expandingHistogram">The other histogram to merge in. It may sit on
    /// any grid; this histogram's grid and cap govern the result.</param>
    /// <remarks>
    /// Congruent grids: this method merges exactly like <see cref="Merge"/>, so an
    /// aligned pair pays nothing for the approximation.
    ///
    /// Mismatched grids: the other's cells cannot be added on this lattice cell for
    /// cell, so each of its cells stands for its count at that cell's midpoint, the
    /// place the source believed those observations to sit. The replay fits those
    /// weighted midpoints into this histogram, expanding this histogram's grid as the
    /// replay needs, the same route a source bin's midpoint takes in <c>Hist</c>'s
    /// approximate merge.
    ///
    /// What stays exact: the observation counts and the sum of bin counts, and the
    /// merged edges covering the fitted values. What is approximate: which
    /// observations sit in which bin, because a whole cell's count stands at one
    /// midpoint. The replay follows this histogram's own grid, so the cell-level
    /// result depends on the replay order; the count identities do not.
    ///
    /// A pair whose replay would pass this histogram's cap throws before anything
    /// changes, like every rejected merge in the house.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when the source's non-empty cells
    /// would need this grid to pass its cap. This histogram keeps its state.</exception>
    public void InexactMerge(ExpandingHistogram expandingHistogram)
    {
        if (CanMergeExactly(expandingHistogram))
        {
            Merge(expandingHistogram);
            return;
        }

        // The all-or-nothing promise: resolve every non-empty source cell's midpoint
        // on this grid before touching any state, so a replay that cannot fit the cap
        // throws with this histogram exactly as it was. The indices are kept, and the
        // commit below uses them, so no midpoint is resolved twice.
        var cells = new long[expandingHistogram._numBins];
        var first = _firstIndex;
        var last = _firstIndex + _numBins - 1;
        for (var j = 0; j < expandingHistogram._numBins; j++)
        {
            if (expandingHistogram._counts[j] == 0) continue;

            // The midpoint of the source's cell j: its lower edge plus half the
            // source's width, the place the source believed that cell's mass sat.
            var lower = expandingHistogram._origin +
                        (double)(expandingHistogram._firstIndex + j) * expandingHistogram._width;
            var cell = CellIndex(lower + expandingHistogram._width / 2.0);
            cells[j] = cell;
            first = Math.Min(first, cell);
            last = Math.Max(last, cell);
        }

        var required = last - first + 1;
        if (required > _maxBins)
        {
            throw new ArgumentException(
                $"Even the approximate merge would need {required} bins, past the cap of {_maxBins}.",
                nameof(expandingHistogram));
        }

        // Grow first, then take the count: a failed allocation leaves the count alone.
        GrowTo(first, last);
        checked { _nobs += expandingHistogram._nobs; }

        for (var j = 0; j < expandingHistogram._numBins; j++)
        {
            var n = expandingHistogram._counts[j];
            if (n == 0) continue;
            _counts[cells[j] - _firstIndex] += n;
        }
    }

    private IEnumerable<double> ComputeEdges()
    {
        var edges = new double[_numBins + 1];
        for (var i = 0; i <= _numBins; i++)
        {
            edges[i] = EdgeAt(_firstIndex + i);
        }

        return edges;
    }

    private IEnumerable<Bin> ComputeBins()
    {
        var bins = new List<Bin>(_numBins);
        for (var i = 0; i < _numBins; i++)
        {
            var lower = EdgeAt(_firstIndex + i);
            var upper = EdgeAt(_firstIndex + i + 1);
            var closedRight = i == _numBins - 1;
            bins.Add(new Bin(lower, upper, true, closedRight, _counts[i]));
        }

        return bins;
    }

    public IEnumerator<Bin> GetEnumerator() => ComputeBins().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => base.ToString() + $" | NumBins={NumBins}, Width={Width}";


    /// <summary>
    /// Represents a bin in an expanding histogram: one cell of the fixed-width grid and
    /// its count. The readout wraps the grid's live cells; the histogram keeps the grid
    /// anchor and the counts, not these objects.
    /// </summary>
    public sealed class Bin : IEquatable<Bin>
    {
        internal Bin(double lower, double upper, bool closedLeft, bool closedRight, long count)
        {
            Lower = lower;
            Upper = upper;
            ClosedLeft = closedLeft;
            ClosedRight = closedRight;
            Nobs = count;
        }

        /// <summary>
        /// Gets the number of observations in the bin.
        /// </summary>
        public long Nobs { get; }

        /// <summary>
        /// Gets the lower bound of the bin.
        /// </summary>
        public double Lower { get; }

        /// <summary>
        /// Gets the upper bound of the bin.
        /// </summary>
        public double Upper { get; }

        /// <summary>
        /// Gets a value that shows if the bin has a closed left side. Expanding
        /// histograms close on the left, so this is always true.
        /// </summary>
        public bool ClosedLeft { get; }

        /// <summary>
        /// Gets a value that shows if the bin has a closed right side. Only the
        /// outermost bin closes on the outside, so this is true for that bin alone.
        /// </summary>
        public bool ClosedRight { get; }

        /// <summary>
        /// Gets the midpoint of the bin: lower plus half the fixed width.
        /// </summary>
        public double Midpoint => Lower + (Upper - Lower) / 2;

        /// <summary>
        /// Determines if the specified value falls within the bin.
        /// </summary>
        /// <param name="value">The value to check.</param>
        /// <returns>True if the bin contains the value, otherwise false.</returns>
        internal bool Contains(double value)
        {
            // strictly outside the bin
            if (value < Lower || value > Upper) return false;
            // strictly inside the bin
            if (Lower < value && value < Upper) return true;

            // potentially on the boundary
            if (value == Lower) return ClosedLeft;
            if (value == Upper) return ClosedRight;

            // should never reach here
            throw new InvalidOperationException("Unexpected state");
        }

        public bool Equals(Bin? other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return Lower == other.Lower
                   && Upper == other.Upper
                   && ClosedLeft == other.ClosedLeft
                   && ClosedRight == other.ClosedRight;
        }

        public override bool Equals(object? obj)
        {
            return ReferenceEquals(this, obj) || obj is Bin other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hashCode = Lower.GetHashCode();
                hashCode = hashCode * 397 ^ Upper.GetHashCode();
                hashCode = hashCode * 397 ^ ClosedLeft.GetHashCode();
                hashCode = hashCode * 397 ^ ClosedRight.GetHashCode();
                return hashCode;
            }
        }

        public static bool operator ==(Bin? left, Bin? right) => Equals(left, right);

        public static bool operator !=(Bin? left, Bin? right) => !Equals(left, right);

        public override string ToString()
        {
            var leftBrace = ClosedLeft ? '[' : '(';
            var rightBrace = ClosedRight ? ']' : ')';
            var binRepr = $"{leftBrace}{Lower}, {Upper}{rightBrace}";

            return $"{nameof(Bin)}(Nobs={Nobs:N0}) | Bin={binRepr}";
        }
    }
}
