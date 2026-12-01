using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace RunningStatistics;

/// <summary>
/// Counts how often each unique observation appears.
/// </summary>
/// <remarks>
/// A key the map never saw reads zero, and reading it does not add it. A fit with a count
/// of zero also does not add the key.
/// </remarks>
/// <typeparam name="TObs">The observation type.</typeparam>
public sealed class CountMap<TObs> : RunningStatisticBase<TObs, CountMap<TObs>>, IReadOnlyDictionary<TObs, long> 
    where TObs : notnull
{
    private readonly Dictionary<TObs, long> _dict;
    private long _nobs;

    // the capacity this object was built with, kept so CloneEmpty hands the clone the
    // same configuration rather than a default-sized dictionary
    private readonly int _capacity;


    /// <summary>
    /// Creates an empty count map with the default comparers.
    /// </summary>
    public CountMap()
    {
        // leave Comparer as null to indicate default comparer is to be used,
        // or to indicate that no ordering is possible
        _dict = [];
    }

    /// <summary>
    /// Creates an empty count map with the given key ordering.
    /// </summary>
    public CountMap(IComparer<TObs>? comparer)
    {
        Comparer = comparer;
        _dict = new Dictionary<TObs, long>();
    }

    /// <summary>
    /// Creates an empty count map with the given key equality comparer.
    /// </summary>
    public CountMap(IEqualityComparer<TObs>? equalityComparer)
    {
        EqualityComparer = equalityComparer;
        _dict = new Dictionary<TObs, long>(equalityComparer);
    }

    /// <summary>
    /// Creates an empty count map with the given key ordering and key equality comparer.
    /// </summary>
    public CountMap(IComparer<TObs>? comparer, IEqualityComparer<TObs>? equalityComparer)
    {
        Comparer = comparer;
        EqualityComparer = equalityComparer;
        _dict = new Dictionary<TObs, long>(equalityComparer);
    }

    /// <summary>
    /// Creates an empty count map with room reserved for the given number of unique keys.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="capacity"/> is negative.
    /// </exception>
    public CountMap(int capacity)
    {
        Require.NonNegative(capacity);
        _capacity = capacity;
        _dict = new Dictionary<TObs, long>(capacity);
    }

    /// <summary>
    /// Creates an empty count map with the given capacity and key ordering.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="capacity"/> is negative.
    /// </exception>
    public CountMap(int capacity, IComparer<TObs>? comparer)
    {
        Require.NonNegative(capacity);
        _capacity = capacity;
        Comparer = comparer;
        _dict = new Dictionary<TObs, long>(capacity);
    }

    /// <summary>
    /// Creates an empty count map with the given capacity and key equality comparer.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="capacity"/> is negative.
    /// </exception>
    public CountMap(int capacity, IEqualityComparer<TObs>? equalityComparer)
    {
        Require.NonNegative(capacity);
        _capacity = capacity;
        EqualityComparer = equalityComparer;
        _dict = new Dictionary<TObs, long>(capacity, equalityComparer);
    }

    /// <summary>
    /// Creates an empty count map with the given capacity, key ordering and key equality
    /// comparer.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="capacity"/> is negative.
    /// </exception>
    public CountMap(int capacity, IComparer<TObs>? comparer, IEqualityComparer<TObs>? equalityComparer)
    {
        Require.NonNegative(capacity);
        _capacity = capacity;
        Comparer = comparer;
        EqualityComparer = equalityComparer;
        _dict = new Dictionary<TObs, long>(capacity, equalityComparer);
    }
    
    
    /// <summary>
    /// Gets the count of a key. A key the map never fitted reads zero.
    /// </summary>
    /// <param name="key">The key whose count to get.</param>
    /// <returns>The count of the key, or zero when the map never fitted it.</returns>
    // ReSharper disable once CanSimplifyDictionaryTryGetValueWithGetValueOrDefault
    public long this[TObs key] => _dict.TryGetValue(key, out var value) ? value : 0;

    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the number of unique observations that the map fitted. Keys with a count of zero
    /// do not count toward this number.
    /// </summary>
    public int Count => _dict.Count;

    /// <summary>
    /// Gets the number of unique observations that the map fitted, as a <c>long</c>.
    /// </summary>
    public long UniqueObs => _dict.Count;

    /// <summary>
    /// Gets an enumerable collection of the keys in the count map.
    /// </summary>
    public IEnumerable<TObs> Keys => _dict.Keys;
    
    /// <summary>
    /// Gets the smallest key, ordered by the comparer the map was built with.
    /// </summary>
    /// <remarks>
    /// An empty map has no minimum key, so the property throws. Use
    /// <see cref="TryGetMinKey(out TObs)"/> for a read that does not throw.
    /// </remarks>
    /// <exception cref="KeyNotFoundException">
    /// Thrown if the count map is empty and no minimum key exists.
    /// </exception>
    public TObs MinKey => TryGetMinKey(out var min)
        ? min
        : throw new KeyNotFoundException("The minimum key does not exist.");

    /// <summary>
    /// Gets the largest key, ordered by the comparer the map was built with.
    /// </summary>
    /// <remarks>
    /// An empty map has no maximum key, so the property throws. Use
    /// <see cref="TryGetMaxKey(out TObs)"/> for a read that does not throw.
    /// </remarks>
    /// <exception cref="KeyNotFoundException">
    /// Thrown if the count map is empty and no maximum key exists.
    /// </exception>
    public TObs MaxKey => TryGetMaxKey(out var max)
        ? max
        : throw new KeyNotFoundException("The maximum key does not exist.");

    /// <summary>
    /// Gets an enumerable collection of the values in the count map.
    /// </summary>
    public IEnumerable<long> Values => _dict.Values;

    /// <summary>
    /// Gets the value comparer used for ordering observations.
    /// </summary>
    public IComparer<TObs>? Comparer { get; }

    /// <summary>
    /// Gets the equality comparer used by the backing dictionary for key equality.
    /// </summary>
    public IEqualityComparer<TObs>? EqualityComparer { get; }
    
    /// <summary>
    /// Gets the observation with the highest count. A tie goes to the smallest key, ordered
    /// by the map's comparer or the default comparer.
    /// </summary>
    /// <remarks>
    /// The result does not depend on the order the keys were fitted. Use
    /// <see cref="TryGetMode(out TObs)"/> for a read that does not throw.
    /// </remarks>
    /// <exception cref="KeyNotFoundException">Thrown when the count map has no observations, or when the mode cannot be found.</exception>
    public TObs Mode => TryGetMode(out var mode)
        ? mode
        : throw new KeyNotFoundException("The mode does not exist.");
    
    /// <summary>
    /// Gets the median of the count map, the result of <c>Quantile(0.5)</c>.
    /// </summary>
    /// <remarks>
    /// The method orders the keys with the map's comparer, or the default comparer when the
    /// map has none. Use <c>Quantile(0.5, comparer)</c> to order with another comparer.
    /// </remarks>
    /// <returns>The median of the count map.</returns>
    public TObs Median => Quantile(0.5);


    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="value"/> is null.
    /// </exception>
    public override void Fit(TObs value)
    {
        Require.NotNull(value, nameof(value));
        UncheckedFit(value, 1);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(TObs value)
    {
        UncheckedFit(value, 1);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="value"/> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="count"/> is negative.
    /// </exception>
    public override void Fit(TObs value, long count)
    {
        Require.NotNull(value, nameof(value));
        Require.NonNegative(count);
        if (count == 0) return; 
        UncheckedFit(value, count);
    }
    
    /// <inheritdoc/>
    public override void UncheckedFit(TObs value, long count)
    {
        checked { _nobs += count; }
        ref var valueCount = ref CollectionsMarshal.GetValueRefOrAddDefault(_dict, value, out _);
        checked { valueCount += count; }
    }

    public override void Merge(CountMap<TObs> countMap)
    {
        foreach (var (key, count) in countMap)
        {
            UncheckedFit(key, count);
        }
    }
    
    public override void Reset()
    {
        _dict.Clear();
        _nobs = 0;
    }
    
    // the clone keeps the ordering comparer, the dictionary's equality comparer and the
    // reserved capacity it was built with, so a clone-then-merge does not rehash
    public override CountMap<TObs> CloneEmpty() => new(_capacity, Comparer, EqualityComparer);
    
    public bool ContainsKey(TObs key) => _dict.ContainsKey(key);
    
    public bool TryGetValue(TObs key, out long value) => _dict.TryGetValue(key, out value);

    /// <summary>
    /// Stores the minimum key in the count map in the given reference and reports whether one
    /// exists. The method does not throw for an empty map.
    /// </summary>
    /// <param name="comparer">The comparer to use for finding the minimum key.
    /// If null, the method uses the default comparer.</param>
    /// <param name="key">Receives the minimum key, or the default of the key type when the map is empty.</param>
    /// <returns>True when the map holds at least one key, false when it is empty.</returns>
    public bool TryGetMinKey(IComparer<TObs>? comparer, out TObs key)
    {
        comparer ??= Comparer<TObs>.Default;

        using var enumerator = _dict.Keys.GetEnumerator();
        if (!enumerator.MoveNext())
        {
            // Every return must assign the out parameter; the false return tells callers
            // to ignore this default key.
            key = default!;
            return false;
        }

        var min = enumerator.Current;
        while (enumerator.MoveNext())
        {
            if (comparer.Compare(enumerator.Current, min) < 0)
            {
                min = enumerator.Current;
            }
        }

        key = min!;
        return true;
    }
    
    /// <summary>
    /// Stores the minimum key in the count map in the given reference and reports whether one
    /// exists. The method does not throw for an empty map.
    /// </summary>
    /// <param name="key">Receives the minimum key, or the default of the key type when the map is empty.</param>
    /// <returns>True when the map holds at least one key, false when it is empty.</returns>
    public bool TryGetMinKey(out TObs key) => TryGetMinKey(Comparer, out key);
    
    /// <summary>
    /// Stores the maximum key in the count map in the given reference and reports whether one
    /// exists. The method does not throw for an empty map.
    /// </summary>
    /// <param name="comparer">The comparer to use for finding the maximum key.
    /// If null, the method uses the default comparer.</param>
    /// <param name="key">Receives the maximum key, or the default of the key type when the map is empty.</param>
    /// <returns>True when the map holds at least one key, false when it is empty.</returns>
    public bool TryGetMaxKey(IComparer<TObs>? comparer, out TObs key)
    {
        comparer ??= Comparer<TObs>.Default;
        
        using var enumerator = _dict.Keys.GetEnumerator();
        if (!enumerator.MoveNext())
        {
            key = default!;
            return false;
        }
        
        var max = enumerator.Current;
        while (enumerator.MoveNext())
        {
            if (comparer.Compare(enumerator.Current, max) > 0)
            {
                max = enumerator.Current;
            }
        }
        
        key = max!;
        return true;
    }
    
    /// <summary>
    /// Stores the maximum key in the count map in the given reference and reports whether one
    /// exists. The method does not throw for an empty map.
    /// </summary>
    /// <param name="key">Receives the maximum key, or the default of the key type when the map is empty.</param>
    /// <returns>True when the map holds at least one key, false when it is empty.</returns>
    public bool TryGetMaxKey(out TObs key) => TryGetMaxKey(Comparer, out key);
    
    /// <summary>
    /// Stores the observation with the highest count in the given reference and reports
    /// whether one exists. A tie goes to the smallest key, ordered by the given comparer or
    /// the default comparer.
    /// </summary>
    /// <param name="comparer">The comparer to use for breaking count ties.
    /// If null, the method uses the default comparer.</param>
    /// <param name="key">Receives the observation with the highest count, or the default of the
    /// observation type when the map is empty.</param>
    /// <returns>True when the map holds at least one observation, false when it is empty.</returns>
    public bool TryGetMode(IComparer<TObs>? comparer, out TObs key)
    {
        comparer ??= Comparer<TObs>.Default;

        // The flag, not a null sentinel, tracks whether a mode candidate was seen: the
        // observation type may be a value type, where a default-filled local is never null.
        TObs mode = default!;
        var maxCount = 0L;
        var found = false;

        foreach (var (entry, count) in this)
        {
            // A candidate takes over when it beats the running count outright, or ties it and
            // orders smaller under the comparer, so the winner does not depend on iteration
            // order. The flag also seeds the running mode with the first entry.
            if (!found || count > maxCount || (count == maxCount && comparer.Compare(entry, mode) < 0))
            {
                mode = entry;
                maxCount = count;
                found = true;
            }
        }

        key = mode;
        return found;
    }
    
    /// <summary>
    /// Stores the observation with the highest count in the given reference and reports
    /// whether one exists. A tie goes to the smallest key, ordered by the map's comparer or
    /// the default comparer.
    /// </summary>
    /// <param name="key">Receives the observation with the highest count, or the default of the
    /// observation type when the map is empty.</param>
    /// <returns>True when the map holds at least one observation, false when it is empty.</returns>
    public bool TryGetMode(out TObs key) => TryGetMode(Comparer, out key);
    
    /// <summary>
    /// Gets the p-th quantile of the count map, with the keys ordered by the given comparer.
    /// </summary>
    /// <remarks>
    /// A value of p at or below 0 returns the minimum key. A value at or above 1 returns the
    /// maximum key. Otherwise the method returns the first key whose cumulative frequency
    /// reaches or passes p.
    /// </remarks>
    /// <param name="p">The quantile to compute. Pass a value between 0 and 1.</param>
    /// <param name="comparer">The comparer to use for ordering the keys.
    /// If null, the method uses the default comparer.</param>
    /// <returns>The p-th quantile of the count map.</returns>
    /// <exception cref="KeyNotFoundException">
    /// Thrown if the count map is empty or if the quantile cannot be found.
    /// </exception>
    public TObs Quantile(double p, IComparer<TObs>? comparer)
    {
        if (Nobs == 0)
        {
            throw new KeyNotFoundException("The count map is empty. The quantile does not exist.");
        }

        switch (p)
        {
            // The end keys come through the non-throwing helpers rather than through the MinKey
            // and MaxKey readouts, so this scan does not depend on how those readouts report a
            // missing extreme. The empty map is rejected above, so the helpers cannot fail here;
            // the fall-through still throws the KeyNotFoundException the old extension body did.
            case <= 0:
                return TryGetMinKey(comparer, out var minKey) ? minKey : throw new KeyNotFoundException("The minimum key does not exist.");
            case >= 1:
                return TryGetMaxKey(comparer, out var maxKey) ? maxKey : throw new KeyNotFoundException("The maximum key does not exist.");
        }

        var cdf = 0.0;
        var nobs = (double)Nobs;

        foreach (var kvp in this.OrderBy(kvp => kvp.Key, comparer))
        {
            cdf += kvp.Value / nobs;
            if (cdf >= p) return kvp.Key;
        }

        // This should be unreachable...
        throw new KeyNotFoundException($"Not able to find the {p} quantile of the count map.");
    }

    /// <summary>
    /// Gets the p-th quantile of the count map, ordered by the map's comparer.
    /// </summary>
    /// <remarks>
    /// A value of p at or below 0 returns the minimum key. A value at or above 1 returns the
    /// maximum key. If the map has no comparer, the method uses the default comparer.
    /// </remarks>
    /// <param name="p">The quantile to compute. Pass a value between 0 and 1.</param>
    /// <returns>The p-th quantile of the count map.</returns>
    public TObs Quantile(double p) => Quantile(p, Comparer);

    /// <summary>
    /// Gets the share of fitted observations that compare at or below a key, ordered by the
    /// given comparer. The key does not have to be one the map fitted.
    /// </summary>
    /// <remarks>
    /// This is the empirical CDF that <see cref="Quantile(double, IComparer&lt;TObs&gt;?)"/>
    /// inverts. The method reads the map and does not change it.
    /// </remarks>
    /// <param name="key">The key at which to evaluate the cumulative distribution.</param>
    /// <param name="comparer">The comparer to use for ordering the keys.
    /// If null, the method uses the default comparer.</param>
    /// <returns>The probability that a fitted observation compares less than or equal to
    /// <paramref name="key"/>; <c>NaN</c> when the map has no observations.</returns>
    public double Cdf(TObs key, IComparer<TObs>? comparer)
    {
        if (Nobs == 0)
        {
            return double.NaN;
        }

        comparer ??= Comparer<TObs>.Default;

        var below = 0L;
        
        foreach (var (entry, count) in this)
        {
            if (comparer.Compare(entry, key) <= 0)
            {
                below += count;
            }
        }

        return (double)below / Nobs;
    }

    /// <summary>
    /// Gets the share of fitted observations that compare at or below a key, ordered by the
    /// map's comparer or the default comparer.
    /// </summary>
    /// <param name="key">The key at which to evaluate the cumulative distribution.</param>
    /// <returns>The probability that a fitted observation compares less than or equal to
    /// <paramref name="key"/>; <c>NaN</c> when the map has no observations.</returns>
    public double Cdf(TObs key) => Cdf(key, Comparer);

    public IEnumerator<KeyValuePair<TObs, long>> GetEnumerator() => _dict.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => base.ToString() + $" | {Count:N0} unique observations";
}
