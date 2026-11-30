using System;
using System.Collections.Generic;

namespace RunningStatistics;

public interface IRunningStatistic
{
    /// <summary>
    /// The number of observations fitted so far.
    /// </summary>
    public long Nobs { get; }

    /// <summary>
    /// Resets the running statistic to its initial state.
    /// </summary>
    public void Reset();

    /// <summary>
    /// Creates a copy of the running statistic that has the same internal parameters and zero
    /// observations.
    /// </summary>
    /// <returns>An empty copy with type <see cref="IRunningStatistic"/></returns>
    public IRunningStatistic CloneEmpty();

    /// <summary>
    /// Creates a deep copy of the running statistic.
    /// </summary>
    /// <returns>A copy with type <see cref="IRunningStatistic"/></returns>
    public IRunningStatistic Clone();

    /// <summary>
    /// Merges the values from another running statistic. This method performs a runtime type
    /// check and throws an <see cref="System.InvalidCastException"/> when
    /// <paramref name="other"/> cannot be cast to the concrete type of this instance. Use the
    /// type-safe <see cref="IRunningStatistic{TObs, TSelf}.Merge"/> when the concrete type is known.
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
    /// Fit validates the observation and applies it only when it is valid. A statistic can
    /// reject an observation, for example NaN or infinity for a numeric statistic. The call
    /// then throws before the statistic changes, so the statistic keeps the state it had
    /// before the call.
    /// </remarks>
    public void Fit(TObs value);

    /// <summary>
    /// Fits a single observation without checking that the observation is valid.
    /// </summary>
    /// <remarks>
    /// This route does no validation: the caller vouches for the observation. An invalid
    /// observation can leave the statistic in a state you cannot read, for example NaN
    /// readouts or an observation count that no longer matches the data. Call this only on
    /// data you have checked already.
    /// </remarks>
    public void UncheckedFit(TObs value);

    /// <summary>
    /// Fits an observed value with the count of times it was observed.
    /// </summary>
    /// <remarks>
    /// Fit validates both arguments and applies them only when both are valid. A rejected
    /// observation or a negative count throws before the statistic changes, so the statistic
    /// keeps the state it had before the call.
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
    /// Fit validates the observations and applies the batch only when every observation is
    /// valid. A rejected observation throws, and the statistic keeps the state it had before
    /// the call. A batch is therefore all applied or not applied at all. This interface does
    /// not fix how a statistic reads the collection, or whether it buffers the values. Each
    /// statistic documents that choice. No exception type is common to every statistic here.
    /// Each statistic documents the type it raises.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="values"/> is null.
    /// </exception>
    public void Fit(IEnumerable<TObs> values);

    /// <summary>
    /// Fits a collection of observations without checking that the observations are valid.
    /// </summary>
    /// <remarks>
    /// This route does no validation of the observations. If the collection holds an
    /// observation the statistic cannot take, the statistic fits part or all of the batch and
    /// can end in a state that may not read back sensibly. Call this only on data you have
    /// checked already.
    /// </remarks>
    public void UncheckedFit(IEnumerable<TObs> values);

    /// <summary>
    /// Fits observations, each with the count of times it was observed.
    /// </summary>
    /// <param name="keyValuePairs">
    /// Each pair holds one observation and the count of times it was observed.
    /// </param>
    /// <remarks>
    /// Fit validates each observation and each count and applies the batch only when all of
    /// them are valid. A rejected pair throws, and the statistic keeps the state it had before
    /// the call. A batch is therefore all applied or not applied at all. This interface does
    /// not fix how a statistic reads the collection, or whether it buffers the values. Each
    /// statistic documents that choice. No exception type is common to every statistic here.
    /// Each statistic documents the type it raises.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="keyValuePairs"/> is null.
    /// </exception>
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
    /// This route does no validation of the observations or the counts. If the collection
    /// holds a pair the statistic cannot take, the statistic fits part or all of the batch and
    /// can end in a state that may not read back sensibly. Call this only on data you have
    /// checked already.
    /// </remarks>
    public void UncheckedFit(IEnumerable<KeyValuePair<TObs, long>> keyValuePairs);

    /// <summary>
    /// Creates a copy of the running statistic that has the same internal parameters and zero
    /// observations.
    /// </summary>
    /// <returns>An empty copy with type <see cref="IRunningStatistic{TObs}"/></returns>
    public new IRunningStatistic<TObs> CloneEmpty();

    /// <summary>
    /// Creates a deep copy of the running statistic.
    /// </summary>
    /// <returns>A copy with type <see cref="IRunningStatistic{TObs}"/></returns>
    public new IRunningStatistic<TObs> Clone();

    /// <summary>
    /// Merges the values from another running statistic of the same observation type. This
    /// method performs a runtime type check and throws an <see cref="System.InvalidCastException"/>
    /// when <paramref name="other"/> cannot be cast to the concrete type of this instance. Use the
    /// type-safe <see cref="IRunningStatistic{TObs, TSelf}.Merge"/> when the concrete type is known.
    /// </summary>
    /// <exception cref="System.InvalidCastException">
    /// Thrown when <paramref name="other"/> is not the same concrete type as this instance.
    /// </exception>
    public void UnsafeMerge(IRunningStatistic<TObs> other);
}

/// <summary>
/// A stronger form of the running statistic interface. This interface also names the concrete
/// type of the running statistic.
/// </summary>
/// <typeparam name="TObs">The type of observation being fit.</typeparam>
/// <typeparam name="TSelf">The concrete type of the running statistic.</typeparam>
public interface IRunningStatistic<TObs, TSelf> : IRunningStatistic<TObs>
    where TSelf : IRunningStatistic<TObs, TSelf>
{
    /// <summary>
    /// Creates a newly initialized copy of the running statistic.
    /// </summary>
    /// <returns>An empty copy with the same concrete type.</returns>
    public new TSelf CloneEmpty();

    /// <summary>
    /// Creates a deep copy of the running statistic. The default implementation in
    /// <see cref="RunningStatisticBase{TObs,TSelf}"/> calls <see cref="CloneEmpty"/> and then
    /// <see cref="Merge(TSelf)"/>. Those two members decide whether <see cref="Clone"/> is correct.
    /// </summary>
    /// <returns>A copy with the same concrete type.</returns>
    public new TSelf Clone();

    /// <summary>
    /// Merges the values from another running statistic of the same concrete type into this
    /// instance. This method is the type-safe counterpart to
    /// <see cref="IRunningStatistic{TObs}.UnsafeMerge(IRunningStatistic{TObs})"/>. The default <see cref="Clone"/>
    /// implementation also calls it.
    /// </summary>
    public void Merge(TSelf other);
}
