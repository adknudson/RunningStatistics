namespace RunningStatistics.Examples.Workarounds;

/// <summary>
/// A CountMap with a ceiling on its unique keys. After a fit that puts UniqueObs past the
/// capacity, the map drops the least frequent keys. The readout names the heavy hitters,
/// the keys the stream leaned on. Merge is approximate once a prune happened. The
/// dropped keys and their counts are gone, so a merged map only knows the keys that
/// survived on both sides.
/// </summary>
public static class BoundedCountMap
{
    /// <summary>
    /// Fits a seeded stream that mixes four heavy levels with one-off noise values, and
    /// reads the heavy hitters back.
    /// </summary>
    public static void CappedStreamExample()
    {
        var rng = new Random(20251130);
        var counter = new CappedCountMap<double>(4);

        // Most of the stream repeats one of four heavy levels. Every tenth draw is a
        // continuous noise value, so it brings a new key. The map prunes that key as
        // soon as the map passes its capacity. The map stays bounded whatever the
        // stream carries.
        for (var i = 0; i < 2000; i++)
        {
            var value = rng.NextDouble() * 100.0;
            if (i % 10 != 0)
            {
                var level = (int)(rng.NextDouble() * 4.0);
                value = 10.0 * (level + 1);
            }
            counter.Fit(value);
        }

        // The unique count stays at the capacity. The observation total keeps counting
        // everything fitted, pruned keys included.
        var unique = counter.UniqueObs;
        var fitted = counter.Observations;

        // The readout lists the retained keys with the largest counts first, so it
        // leads with the heavy hitters of the stream. The four heavy levels are what
        // survives the pruning.
        var heavy = counter.HeavyHitters;
        var topKey = heavy[0].Key;
        var topCount = heavy[0].Value;
        var levelCount = counter[10.0];
    }

    /// <summary>
    /// Merges two capped counters that both pruned, and states what the merged picture
    /// can and cannot say.
    /// </summary>
    public static void MergeAfterPruningExample()
    {
        var first = new CappedCountMap<double>(3);
        var firstRng = new Random(20251130);
        for (var i = 0; i < 600; i++)
        {
            var level = (int)(firstRng.NextDouble() * 5.0);
            first.Fit(10.0 * (level + 1));
        }

        var second = new CappedCountMap<double>(3);
        var secondRng = new Random(20251131);
        for (var i = 0; i < 600; i++)
        {
            var level = (int)(secondRng.NextDouble() * 5.0);
            second.Fit(100.0 - 10.0 * (level + 1));
        }

        first.Merge(second);

        // Both sides pruned: five distinct levels fight over three slots on each side.
        // The merge folds only the keys each side kept, so a key pruned on one side
        // contributes none of its count. That makes Merge approximate once a prune
        // happened. The observation total still counts everything both sides fitted,
        // so only the per-key picture is approximate.
        var mergedUnique = first.UniqueObs;
        var mergedFitted = first.Observations;
    }
}

/// <summary>
/// A CountMap with a ceiling on its unique keys. After a fit that puts UniqueObs past the
/// capacity, the map drops the least frequent keys. The observation total keeps counting
/// everything fitted, so the total stays exact and only the per-key counts lose the
/// pruned keys. Merge is approximate once a prune happened, because the dropped keys and
/// their counts are gone from the map.
/// </summary>
public sealed class CappedCountMap<TObs> where TObs : notnull
{
    public int Capacity { get; }

    private CountMap<TObs> _map = new CountMap<TObs>();
    private long _fitted;

    public CappedCountMap(int capacity)
    {
        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(capacity), capacity, "The capacity must be at least 1.");
        }

        Capacity = capacity;
    }

    /// <summary>
    /// The count of every observation ever fitted, pruned keys included.
    /// </summary>
    public long Observations => _fitted;

    /// <summary>
    /// The number of keys the map still holds. This never passes the capacity.
    /// </summary>
    public long UniqueObs => _map.UniqueObs;

    /// <summary>
    /// Reads the retained count of one key. A pruned or never fitted key answers 0.
    /// </summary>
    public long this[TObs key] => _map[key];

    /// <summary>
    /// Gets the retained keys ordered by count, largest count first.
    /// </summary>
    public List<KeyValuePair<TObs, long>> HeavyHitters
    {
        get
        {
            // The counts stay long, so negating one sorts the entries with the largest
            // count first. That order needs no comparer object.
            return [.. _map.OrderBy(pair => -pair.Value)];
        }
    }

    public void Fit(TObs value)
    {
        Fit(value, 1);
    }

    public void Fit(TObs value, long count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), "Count must be non-negative.");
        if (count == 0) return;

        _map.Fit(value, count);
        checked { _fitted += count; }
        Prune();
    }

    /// <summary>
    /// Folds another capped counter into this one. Merge is approximate once either
    /// side pruned: the dropped keys and their counts are already gone, so the merged
    /// per-key counts only cover the keys that survived. The observation total stays
    /// exact for everything fitted.
    /// </summary>
    public void Merge(CappedCountMap<TObs> other)
    {
        _map.Merge(other._map);
        checked { _fitted += other.Observations; }
        Prune();
    }

    public void Reset()
    {
        _map = _map.CloneEmpty();
        _fitted = 0;
    }

    private void Prune()
    {
        // One fit adds at most one new key, so one removal is normally enough. The
        // loop keeps the map under the capacity in every case.
        while (_map.UniqueObs > Capacity)
        {
            // Find the entry with the smallest count. The map's iteration order picks
            // the winner among ties, and the entry's position names it for the copy
            // below, so this loop never compares the keys of the generic type.
            var dropIndex = 0;
            var smallest = long.MaxValue;
            var index = 0;
            foreach (var (key, count) in _map)
            {
                if (count < smallest)
                {
                    smallest = count;
                    dropIndex = index;
                }
                index++;
            }

            // Rebuild without that entry. The CountMap keeps no public way to remove
            // one key, so the rebuild refits the surviving entries into a fresh map.
            var kept = _map.CloneEmpty();
            var copyIndex = 0;
            foreach (var (key, count) in _map)
            {
                if (copyIndex != dropIndex)
                    kept.Fit(key, count);
                copyIndex++;
            }
            _map = kept;
        }
    }
}
