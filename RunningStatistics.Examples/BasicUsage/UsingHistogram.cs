namespace RunningStatistics.Examples.BasicUsage;

/// <summary>
/// Shows the Histogram statistic: building from a list of edges, the closure rules LeftClosed
/// and EndsClosed, reading the bins and their bounds, the out-of-bounds counters, and the
/// exact merge of two histograms that share their edges against the approximate merge of
/// two that do not.
/// </summary>
public static class UsingHistogram
{
    /// <summary>
    /// Builds a histogram from an edges list and reads the bins.
    /// </summary>
    public static void BuildFromEdgesExample()
    {
        // The constructor takes the edges in strictly increasing order. Each edge sits on
        // the border of the bins it touches, so four edges make three bins.
        var histogram = new Histogram([0.0, 2.0, 4.0, 6.0]);

        histogram.Fit(1.0);
        histogram.Fit(3.0, 5);
        histogram.Fit(5.0);

        var binCount = histogram.NumBins;
        var edges = histogram.Edges;

        // Each bin carries its bounds, its midpoint, and its count. The midpoint stands in
        // for where the observations inside that bin fell.
        foreach (var bin in histogram.Bins)
        {
            var lower = bin.Lower;
            var upper = bin.Upper;
            var midpoint = bin.Midpoint;
            var nobs = bin.Nobs;
        }
    }

    /// <summary>
    /// Fits a value that sits on an edge and shows where the two closure flags send it.
    /// </summary>
    public static void ClosureFlagsExample()
    {
        // LeftClosed picks which side of every bin holds its edge. With the default true,
        // the bins read [0, 2) and [2, 4], so an observation on the shared edge 2 belongs
        // to the bin that starts there.
        var leftClosed = new Histogram([0.0, 2.0, 4.0]);
        leftClosed.Fit(2.0);
        var leftFlag = leftClosed.LeftClosed;

        // With the flag set to false, the bins read [0, 2] and (2, 4], so the same edge
        // value belongs to the bin that ends there instead.
        var rightClosed = new Histogram([0.0, 2.0, 4.0], leftClosed: false);
        rightClosed.Fit(2.0);
        var rightFlag = rightClosed.LeftClosed;

        // EndsClosed closes the outer end of the end bins. With the default true, the top
        // edge 4 sits inside the last bin, so an observation there lands in a bin.
        var withEnds = new Histogram([0.0, 2.0, 4.0]);
        withEnds.Fit(4.0);

        // With EndsClosed false, the last bin reads [2, 4). The top edge falls outside
        // every bin, so the observation at 4 lands in the upper out-of-bounds counter
        // instead of in a bin.
        var openEnds = new Histogram([0.0, 2.0, 4.0], endsClosed: false);
        openEnds.Fit(4.0);
        var endsFlag = openEnds.EndsClosed;
    }

    /// <summary>
    /// Counts observations that sit outside the outer edges.
    /// </summary>
    public static void OutOfBoundsExample()
    {
        var histogram = new Histogram([10.0, 20.0, 30.0]);
        histogram.Fit(5.0);
        histogram.Fit(12.0);
        histogram.Fit(35.0, 2);

        // The readout is a tuple with one counter per side. Destructuring names both
        // halves in one line, and the histogram bins hold only the observations inside the
        // outer edges.
        var (lower, upper) = histogram.OutOfBoundsCounts;
    }

    /// <summary>
    /// Merges two histograms that share their edges, then merges a pair that does not.
    /// </summary>
    public static void MergeExample()
    {
        var first = new Histogram([0.0, 2.0, 4.0]);
        first.Fit(1.0);

        var second = new Histogram([0.0, 2.0, 4.0]);
        second.Fit(3.0, 3);

        // Merge adds the counts of the matching bins directly, so the merged counts stay
        // exact. The two histograms must agree on every bin: same edges and same closure
        // flags. When they disagree, Merge throws and leaves the receiver untouched, since
        // Merge cannot add counts that sit on different grids without a guess.
        first.Merge(second);

        // InexactMerge opts into that guess instead. It replays each source bin's count at
        // that bin's midpoint, so the merged counts only say approximately where the
        // source's observations fell. A caller picks it when the edges differ and an
        // approximate answer is acceptable.
        var otherGrid = new Histogram([0.0, 3.0, 5.0]);
        otherGrid.Fit(4.0);
        first.InexactMerge(otherGrid);

        var totalNobs = first.Nobs;
    }
}
