namespace RunningStatistics.Examples.AdvancedUsage;

/// <summary>
/// Holds observations that carry no ordering of their own. The generic Extrema and the CountMap
/// both take an IComparer, so a record-like type gets the ordering the caller wants: a sensor
/// reading ranked by its priority field first and by its severity field second. One CountMap
/// read passes a different comparer for a single call, so that one answer follows another order.
/// </summary>
public static class UsingCustomComparerTypes
{
    /// <summary>
    /// Fits sensor readings into an Extrema built with a comparer and reads the two extremes
    /// through the non-throwing TryGetMin and TryGetMax.
    /// </summary>
    public static void PriorityOrderedExtremaExample()
    {
        // SensorReading has no Compare method and no less-than operator, so
        // Comparer<SensorReading>.Default cannot rank one reading against another. The
        // statistic therefore takes a comparer through the constructor. That comparer is
        // the whole definition of "smaller" here: ByPriorityFirst ranks the priority field
        // first and reads the severity field only when two priorities match.
        var extrema = new Extrema<SensorReading>(new ByPriorityFirst());
        extrema.Fit(new SensorReading(2.5, 1));
        extrema.Fit(new SensorReading(9.0, 3));
        extrema.Fit(new SensorReading(1.0, 3));
        extrema.Fit(new SensorReading(4.0, 2));

        // The minimum follows the comparer, not the numbers inside the record. Priority 1 is
        // the lowest priority fitted here, so the minimum is the reading whose severity is 2.5,
        // even though the reading whose severity is 1.0 carries the smaller severity.
        // The generic Extrema has no NaN to hand back for a missing extreme, so TryGetMin
        // stores the extreme in an out-parameter and returns whether one exists at all.
        var hasMin = extrema.TryGetMin(out var leastUrgent);

        // The maximum sits at the highest priority. Two readings share priority 3, so the
        // severity breaks that tie and the maximum is the reading whose severity is 9.
        var hasMax = extrema.TryGetMax(out var mostUrgent);

        // MinCount and MaxCount count the readings that tie at each extreme under this
        // comparer, so both read 1 here: no priority-1 or priority-3 severity repeats.
        var minCount = extrema.MinCount;
        var maxCount = extrema.MaxCount;
    }

    /// <summary>
    /// Counts the same readings with a CountMap and reads one count by key. Equality, not the
    /// comparer, decides which readings are one key.
    /// </summary>
    public static void ReadingCountsExample()
    {
        // The map keeps the comparer beside the counts, so its ordered readouts rank the keys
        // the same way the Extrema above does.
        var readings = new CountMap<SensorReading>(new ByPriorityFirst());
        var filingClerk = new SensorReading(2.5, 1);
        readings.Fit(filingClerk);
        readings.Fit(new SensorReading(9.0, 3));
        readings.Fit(new SensorReading(1.0, 3));
        readings.Fit(new SensorReading(2.5, 1), 2);

        // Equality answers which readings are the same key, so this lookup is separate from
        // any ordering. A reading built here with the same severity and the same priority is
        // one key with the reading fitted above, whatever the comparer said about order. The
        // count is 3, because the weighted fit added two more of that reading.
        var urgentCount = readings[new SensorReading(2.5, 1)];

        // The map answers 0 for a key it never fitted, so a miss costs no error. That
        // read does not add the key to the map either.
        var neverFiled = readings[new SensorReading(7.5, 9)];

        // Count answers how many unique keys the map holds and Nobs how many observations
        // it fitted, so the two numbers differ once the caller used a weighted fit.
        var uniqueKeys = readings.Count;
        var totalReadings = readings.Nobs;

        // MinKey and MaxKey order the keys by the comparer the map was built with, so they
        // answer the lowest and the highest priority readings.
        var lowestKey = readings.MinKey;
        var highestKey = readings.MaxKey;
    }

    /// <summary>
    /// Passes an ad-hoc comparer to one read instead of the constructor's comparer, so one
    /// answer follows the severity field alone.
    /// </summary>
    public static void AdHocComparerExample()
    {
        var readings = new CountMap<SensorReading>(new ByPriorityFirst());
        readings.Fit(new SensorReading(2.5, 1));
        readings.Fit(new SensorReading(9.0, 3));
        readings.Fit(new SensorReading(1.0, 3));
        readings.Fit(new SensorReading(4.0, 2));

        // MinKey and MaxKey can only use the comparer the map was built with, because a
        // property takes no arguments. The two-argument TryGetMinKey and TryGetMaxKey are the
        // route that takes a comparer for one call, so the caller can rank the keys by another
        // field for that read alone.
        // SeverityFirst ignores the priority field, so the coldest key here is the reading whose
        // severity is 1.0, a reading that the priority order does not answer.
        var hasColdest = readings.TryGetMinKey(new SeverityFirst(), out var coldestBySeverity);

        // The same read in the map's own order answers the priority-3 reading whose severity
        // is 9, because priority decides first there.
        var priorityOrderMax = readings.MaxKey;

        // Quantile takes a comparer as well, so a whole ordered readout can follow the ad-hoc
        // order. The median by severity is the reading whose severity is 2.5. The scan walks the
        // severities 1.0, 2.5, 4.0, and 9.0 and accepts the first key at which the running share
        // of the four observations reaches one half.
        var medianBySeverity = readings.Quantile(0.5, new SeverityFirst());

        // The one-argument Quantile uses the map's own comparer instead, so the median there
        // follows the priority order and answers the priority-2 reading whose severity is 4.
        var medianByPriority = readings.Quantile(0.5);
    }
}

/// <summary>
/// One observation that carries no ordering of its own: a severity measurement and the priority
/// the reading was filed at. Equality decides whether two readings are the same CountMap key,
/// so it stays separate from every comparer. Two readings with the same severity and the same
/// priority are one key, whatever order a caller asked for.
/// </summary>
public struct SensorReading
{
    public double Severity;
    public int Priority;

    public SensorReading(double severity, int priority)
    {
        Severity = severity;
        Priority = priority;
    }

    public bool Equals(SensorReading other) => Severity == other.Severity && Priority == other.Priority;
    public override bool Equals(object other) => other is SensorReading reading && Equals(reading);
    public override int GetHashCode() => Severity.GetHashCode() ^ (Priority.GetHashCode() << 2);

    public static bool operator ==(SensorReading left, SensorReading right) => left.Equals(right);
    public static bool operator !=(SensorReading left, SensorReading right) => !left.Equals(right);
}

/// <summary>
/// Ranks readings by priority first and by severity second.
/// </summary>
public sealed class ByPriorityFirst : IComparer<SensorReading>
{
    // A comparer answers negative, zero, or positive: below, equal to, or above. The
    // priority difference answers the order most of the time, and the severity breaks a
    // tie between readings that share a priority.
    public int Compare(SensorReading left, SensorReading right)
    {
        var byPriority = left.Priority - right.Priority;
        return byPriority != 0 ? byPriority : left.Severity.CompareTo(right.Severity);
    }
}

/// <summary>
/// Ranks readings by severity alone, the order one ad-hoc call asks for.
/// </summary>
public sealed class SeverityFirst : IComparer<SensorReading>
{
    public int Compare(SensorReading left, SensorReading right) => left.Severity.CompareTo(right.Severity);
}
