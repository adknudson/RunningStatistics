using System.Collections.Generic;

namespace RunningStatistics;

public interface IRunningStatistic
{
    /// <summary>
    /// The number of observations fitted so far.
    /// </summary>
    public long Nobs { get; }

    /// <summary>
    /// Reset the running statistic to its initial state.
    /// </summary>
    public void Reset();

    /// <summary>
    /// Create a copy of the running statistic with the same internal parameters but with zero observations.
    /// </summary>
    /// <returns>An empty copy with type <see cref="IRunningStatistic"/></returns>
    public IRunningStatistic CloneEmpty();

    /// <summary>
    /// Create a deep copy of the running statistic.
    /// </summary>
    /// <returns>A copy with type <see cref="IRunningStatistic"/></returns>
    public IRunningStatistic Clone();

    /// <summary>
    /// Merge the values from another running statistic. This method performs a runtime type check and
    /// will throw an <see cref="System.InvalidCastException"/> if <paramref name="other"/> cannot be
    /// cast to the concrete type of this instance. For a type-safe alternative, use
    /// <see cref="IRunningStatistic{TObs, TSelf}.Merge"/> when the concrete type is known.
    /// </summary>
    /// <exception cref="System.InvalidCastException">
    /// Thrown when <paramref name="other"/> is not the same concrete type as this instance.
    /// </exception>
    public void UnsafeMerge(IRunningStatistic other);
}

/// <summary>
/// The common interface for all statistics that can fit observations of type <see cref="TObs"/>.
/// </summary>
/// <typeparam name="TObs">The type of observation being fit.</typeparam>
public interface IRunningStatistic<TObs> : IRunningStatistic
{
    /// <summary>
    /// Fits a single observation.
    /// </summary>
    /// <remarks>
    /// Fit validates the observation and fits it only when it is valid. An observation the
    /// statistic rejects, such as NaN or infinity for a numeric statistic, throws before the
    /// statistic changes at all, so it keeps exactly the state it had before the call.
    /// </remarks>
    public void Fit(TObs value);

    /// <summary>
    /// Fits a single observation without checking that the observation is valid.
    /// </summary>
    /// <remarks>
    /// This route does no validation: the caller vouches for the observation. An invalid
    /// observation can leave the statistic in a state you cannot read, such as NaN readouts
    /// or an observation count that no longer matches the data. Call this only on data you
    /// have checked already.
    /// </remarks>
    public void UncheckedFit(TObs value);

    /// <summary>
    /// Fits an observed value together with the count of times it was observed.
    /// </summary>
    /// <remarks>
    /// Fit validates both arguments and fits them only when they are both valid. An observation
    /// the statistic rejects, or a negative count, throws before the statistic changes at all,
    /// so the statistic keeps exactly the state it had before the call.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="count"/> is negative.
    /// </exception>
    public void Fit(TObs value, long count);

    /// <summary>
    /// Fits an observed value with its count without checking that the arguments are valid.
    /// </summary>
    /// <remarks>
    /// This route does no validation of the observation or the count. An invalid argument can
    /// leave the statistic in a state you cannot read, and the observation count can end up
    /// wrong for the data. Call this only on data you have checked already.
    /// </remarks>
    public void UncheckedFit(TObs value, long count);

    /// <summary>
    /// Fits a collection of observations.
    /// </summary>
    /// <remarks>
    /// Fit validates each observation as it reads it, and a rejected one throws with the
    /// statistic left exactly as it was: a batch is all applied or not applied at all.
    /// The collection is read once and is never copied, so a one-shot generator or a
    /// sequence larger than memory both work. Observations after the rejected one are not
    /// read.
    /// </remarks>
    public void Fit(IEnumerable<TObs> values);

    /// <summary>
    /// Fits a collection of observations without checking that the observations are valid.
    /// </summary>
    /// <remarks>
    /// This route does no validation, and it fits the observations one at a time. An
    /// observation the statistic cannot take, part-way through the collection, applies
    /// every observation before it and stops there. The statistic then holds part of the
    /// batch, and the observations after the rejected one are not read. Call this only on
    /// data you have checked already.
    /// </remarks>
    public void UncheckedFit(IEnumerable<TObs> values);

    /// <summary>
    /// Fits observations together with the count of times each was observed.
    /// </summary>
    /// <param name="keyValuePairs">
    /// Each pair holds one observation and the count of times it was observed.
    /// </param>
    /// <remarks>
    /// Fit validates each observation and each count as it reads the pairs, and a rejected
    /// pair throws with the statistic left exactly as it was: a batch is all applied or not
    /// applied at all. The collection is read once and is never copied, so a one-shot
    /// generator or a sequence larger than memory both work. Pairs after the rejected one
    /// are not read.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the count in one of the pairs is negative.
    /// </exception>
    public void Fit(IEnumerable<KeyValuePair<TObs, long>> keyValuePairs);

    /// <summary>
    /// Fits observations with their counts without checking that the arguments are valid.
    /// </summary>
    /// <param name="keyValuePairs">
    /// Each pair holds one observation and the count of times it was observed.
    /// </param>
    /// <remarks>
    /// This route does no validation of the observations or the counts, and it fits the
    /// pairs one at a time. A pair the statistic cannot take, part-way through the
    /// collection, applies every pair before it and stops there. The statistic then holds
    /// part of the batch, and the pairs after the rejected one are not read. Call this only
    /// on data you have checked already.
    /// </remarks>
    public void UncheckedFit(IEnumerable<KeyValuePair<TObs, long>> keyValuePairs);

    /// <summary>
    /// Create a copy of the running statistic with the same internal parameters but with zero observations.
    /// </summary>
    /// <returns>An empty copy with type <see cref="IRunningStatistic{TObs}"/></returns>
    public new IRunningStatistic<TObs> CloneEmpty();

    /// <summary>
    /// Create a deep copy of the running statistic.
    /// </summary>
    /// <returns>A copy with type <see cref="IRunningStatistic{TObs}"/></returns>
    public new IRunningStatistic<TObs> Clone();

    /// <summary>
    /// Merge the values from another running statistic of the same observation type. This method
    /// performs a runtime type check and will throw an <see cref="System.InvalidCastException"/> if
    /// <paramref name="other"/> cannot be cast to the concrete type of this instance. For a type-safe
    /// alternative, use <see cref="IRunningStatistic{TObs, TSelf}.Merge"/> when the concrete type is known.
    /// </summary>
    /// <exception cref="System.InvalidCastException">
    /// Thrown when <paramref name="other"/> is not the same concrete type as this instance.
    /// </exception>
    public void UnsafeMerge(IRunningStatistic<TObs> other);
}


/// <summary>
/// A stronger version of the running statistic interface that allows for more specific type information.
/// </summary>
/// <typeparam name="TObs">The type of observation being fit.</typeparam>
/// <typeparam name="TSelf">The concrete type of the running statistic.</typeparam>
public interface IRunningStatistic<TObs, TSelf> : IRunningStatistic<TObs>
    where TSelf : IRunningStatistic<TObs, TSelf>
{
    /// <summary>
    /// Create a newly initialized copy of the running statistic.
    /// </summary>
    /// <returns>An empty copy with the same concrete type.</returns>
    public new TSelf CloneEmpty();

    /// <summary>
    /// Create a deep copy of the running statistic. The default implementation in
    /// <see cref="RunningStatisticBase{TObs,TSelf}"/> calls <see cref="CloneEmpty"/> followed by
    /// <see cref="Merge"/>, so those two members decide whether <see cref="Clone"/> is correct.
    /// </summary>
    /// <returns>A copy with the same concrete type.</returns>
    public new TSelf Clone();

    /// <summary>
    /// Merge the values from another running statistic of the same concrete type into this instance.
    /// This is the type-safe counterpart to <see cref="IRunningStatistic{TObs}.UnsafeMerge"/> and
    /// is also used internally by the default <see cref="Clone"/> implementation.
    /// </summary>
    public void Merge(TSelf other);
}
