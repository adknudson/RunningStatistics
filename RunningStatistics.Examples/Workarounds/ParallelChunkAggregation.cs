namespace RunningStatistics.Examples.Workarounds;

/// <summary>
/// Splits one seeded dataset into chunks, builds a per-chunk statistic from CloneEmpty, and
/// merges the chunk results into one answer. Mergeable statistics make the merged result
/// order-stable. Floating-point folds round differently per order, so exact-value
/// comparisons against a plain loop can fail.
/// </summary>
public static class ParallelChunkAggregation
{
    /// <summary>
    /// Chunks a seeded dataset, builds one Variance and one Extrema per chunk from
    /// CloneEmpty, and merges the results.
    /// </summary>
    public static void ChunkThenMergeExample()
    {
        var rng = new Random(20251130);
        var values = new List<double>();
        for (var i = 0; i < 1200; i++)
        {
            values.Add(rng.NextDouble() * 50.0);
        }

        // CloneEmpty hands out a fresh statistic that carries the same shape as the
        // prototype, for example the same bin grid for a binned statistic. Each chunk
        // therefore starts from the right initial state, and a worker could fill one
        // part per thread.
        var prototype = new Variance();
        var chunkSize = 150;

        var parts = new List<Variance>();
        for (var start = 0; start < values.Count; start += chunkSize)
        {
            var part = prototype.CloneEmpty();
            var end = Math.Min(start + chunkSize, values.Count);
            for (var i = start; i < end; i++)
            {
                part.Fit(values[i]);
            }
            parts.Add(part);
        }

        // Merge is associative and commutative for these mergeable statistics, so the
        // merged answer does not depend on the chunk order. The merge folds the same
        // observations in every order, which is what makes a chunked run reproducible.
        var merged = prototype.CloneEmpty();
        foreach (var part in parts)
        {
            merged.Merge(part);
        }

        // The chunked answer matches the plain loop only within a small tolerance.
        // Floating-point folds round differently when the order changes, so compare
        // merged readouts with a tolerance, never with an exact-value test.
        var sequential = new Variance();
        sequential.Fit(values);
        var mergedValue = merged.Value;
        var sequentialValue = sequential.Value;
        var difference = Math.Abs(mergedValue - sequentialValue);

        // Extrema are the exception among the readouts above: min and max pick one of
        // the stored doubles, so the chunked extremes compare exactly equal to the
        // plain-loop extremes.
        var extremaPrototype = new Extrema();
        var mergedExtrema = extremaPrototype.CloneEmpty();
        for (var start = 0; start < values.Count; start += chunkSize)
        {
            var part = extremaPrototype.CloneEmpty();
            var end = Math.Min(start + chunkSize, values.Count);
            for (var i = start; i < end; i++)
            {
                part.Fit(values[i]);
            }
            mergedExtrema.Merge(part);
        }

        var fullExtrema = new Extrema();
        fullExtrema.Fit(values);
        var extremesAgree = mergedExtrema.Min == fullExtrema.Min;
        var mergedLowEnd = mergedExtrema.Min;
    }
}
