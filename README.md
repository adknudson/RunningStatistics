# RunningStatistics

Online (single-pass) algorithms for statistical measures. Useful for streaming and big data.

This package is [available on NuGet](https://www.nuget.org/packages/RunningStatistics/)

```
dotnet add package RunningStatistics
```

Supports .NET 10+. If you need support for an older framework, use version 3 of the library.

## Statistics

| Statistic     | Fits                                                               | Reads out                                                                                            |
|:--------------|:-------------------------------------------------------------------|:-----------------------------------------------------------------------------------------------------|
| Mean          | `double`                                                           | `Value`                                                                                              |
| ExponentiallyWeightedMean | `double`, with a smoothing factor `alpha` in (0, 1) (default 0.1) | `Value`, `Alpha`                                                                                     |
| WeightedMovingAverage | `double`, over a window of the last `windowSize` observations (default 10) | `Value`, `WindowSize`, `Window`                                                                      |
| GeometricMean | `double`                                                           | `Value`                                                                                              |
| Sum           | `double`                                                           | `Value`, `Mean`                                                                                      |
| Sum\<T\>      | any type implementing `IAdditionOperators` and `IAdditiveIdentity` | `Value`; `Mean` for any type implementing `INumberBase`                                              |
| Variance      | `double`                                                           | `Value`, `Mean`, `StandardDeviation`                                                                 |
| Extrema       | `double`                                                           | `Min`, `Max`, `MinCount`, `MaxCount`, `Range`                                                        |
| Extrema\<T\>  | any type ordered by an `IComparer<T>` given in the constructor     | `Min`, `Max`, `MinCount`, `MaxCount`, `TryGetMin`, `TryGetMax`; `Range` as an extension               |
| Moments       | `double`                                                           | `Mean`, `Variance`, `StandardDeviation`, `Skewness`, `Kurtosis`, `ExcessKurtosis`                    |
| EmpiricalCdf  | `double`, into `numBins` bins (default 200)                        | `NumBins`, `Quantile(p)`, `Cdf(x)`, `Median`, `Min`, `Max`                                           |
| Histogram     | `double`, into bins given as `edges`                               | `NumBins`, `Bins`, `Edges`, `OutOfBoundsCounts`, `LeftClosed`, `EndsClosed`, iteration over `Bin`s with `Lower`, `Upper`, `Midpoint`, `Nobs` |
| ExpandingHistogram | `double`, on a fixed-width grid given as `edges`, expanding outward; state grows with the data's range (bin cap default 100000) | `NumBins`, `MaxBins`, `Width`, `Bins`, `Edges`, iteration over `Bin`s with `Lower`, `Upper`, `Midpoint`, `Nobs` |
| BoundedHistogram | `double`, into at most `maxBins` adaptive bins (default 1000)      | `NumBins`, `MaxBins`, `Bins`, `Edges`, `Min`, `Max`, `Mean`, `Median`, `Quantile(p)`, `Cdf(x)`, iteration over `Bin`s with `Center`, `Nobs` |
| CountMap\<T\> | any type                                                           | a read-only dictionary (`this[key]`, `Count`, `Keys`, `Values`); `UniqueObs`, `Mode`, `Median`, `Quantile(p)`, `MinKey`, `MaxKey`, `TryGetMinKey`, `TryGetMaxKey`; `Mean`, `Variance`, `StandardDeviation`, `Skewness`, `Kurtosis`, `ExcessKurtosis`, `Sum` as extensions for numeric keys |
| Normal        | `double`                                                           | `Mean`, `Variance`, `StandardDeviation`, `Pdf(x)`, `Cdf(x)`, `Quantile(p)`                           |
| LogNormal     | `double`                                                           | `Mu`, `Sigma`, `Pdf(x)`, `Cdf(x)`, `Quantile(p)`                                                    |
| Beta          | `bool`                                                             | `Successes`, `Failures`, `Mean`, `Median`, `Mode`, `Variance`, `Pdf(x)`, `Cdf(x)`, `Quantile(p)`     |
| ReservoirSample\<T\> | any type; constructor sets sample size `k` (optionally a `seed` or a `Random` to pin the draws) | `Sample`, `SampleCount`, `SampleSize`; `Nobs` counts every observation, not just the sample         |
| HyperLogLog\<T\> | any type, hashed to 64 bits (default built-in hash pushed through a bit mixer; `hasher` optional) | `Estimate`, `StandardError`, `Precision`                                                             |
| CountMinSketch\<T\> | any type, hashed to 64 bits; constructor sets `k` hash families and width `w` (default 50 × 1000), `hasher` optional | `Count(x)` (upper bound on occurrences), `NumHash`, `Width`, `Cells`                                 |
| Cauchy        | `double`, into `numBins` bins (default 200)                        | `Location`, `Scale`, `Pdf(x)`, `Cdf(x)`, `Quantile(p)`; `NumBins`                                    |
| Gamma         | `double`                                                           | `Mean`, `Alpha`, `Theta`, `Pdf(x)`, `Cdf(x)`, `Quantile(p)`                                         |

Numeric readouts report `NaN` when there are too few observations, instead of throwing; the `TryGet` variants report whether a value exists and return it through an out-parameter. `Histogram`, `ExpandingHistogram`, `BoundingHistogram`, `EmpiricalCdf`, `ExponentiallyWeightedMean` and `WeightedMovingAverage` offer `InexactMerge`, an explicit opt-in approximate merge; `Merge` throws `ArgumentException` for incompatible statistics.

### CountMap versatility

A `CountMap<T>` keeps the full histogram of everything it fitted — every unique observation and its count — so it can stand in for several other statistics at once. It answers mode, median, quantiles, extremes and cumulative distribution (`Mode`, `Median`, `Quantile(p)`, `Cdf(x)`, `MinKey`, `MaxKey`) exactly, and for numeric keys the extensions `Mean()`, `Sum()`, `Variance()`, `StandardDeviation()`, `Skewness()`, `Kurtosis()` and `ExcessKurtosis()`. Its entries are the value-and-count pairs every statistic's `Fit` overload takes, so one map can rebuild the stream inside any other statistic:

```csharp
var counts = new CountMap<double>();
// ... fitted with observations ...
var moments = new Moments();
moments.Fit(counts); // replays the whole stream, one weighted fit per unique value
```

The trade-off is exactness against memory: the map keeps one entry per unique observation, so it is exact but grows with the data, while the binned `EmpiricalCdf` and `Histogram` stay small and approximate. See `AdvancedUsage/DerivingStatisticsFromCountMap.cs` in the examples project for the full tour.

## Common Interface

All running statistics implement the following interfaces:

```csharp
public interface IRunningStatistic
{
    public long Nobs { get; }

    public void Reset();

    public IRunningStatistic CloneEmpty();

    public IRunningStatistic Clone();

    public void UnsafeMerge(IRunningStatistic other);
}

public interface IRunningStatistic<TObs> : IRunningStatistic
{
    public void Fit(TObs value);

    public void UncheckedFit(TObs value);

    public void Fit(TObs value, long count);

    public void UncheckedFit(TObs value, long count);

    public void Fit(IEnumerable<TObs> values);

    public void UncheckedFit(IEnumerable<TObs> values);

    public void Fit(IEnumerable<KeyValuePair<TObs, long>> keyValuePairs);

    public void UncheckedFit(IEnumerable<KeyValuePair<TObs, long>> keyValuePairs);

    public new IRunningStatistic<TObs> CloneEmpty();

    public new IRunningStatistic<TObs> Clone();

    public void UnsafeMerge(IRunningStatistic<TObs> other);
}

public interface IRunningStatistic<TObs, TSelf> : IRunningStatistic<TObs>
    where TSelf : IRunningStatistic<TObs, TSelf>
{
    public new TSelf CloneEmpty();

    public new TSelf Clone();

    public void Merge(TSelf other);
}
```

The interface is layered as three interfaces of increasing specificity. `IRunningStatistic` is the
most generic and allows mixed running statistics in a collection. `IRunningStatistic<TObs>`
adds the type of observations the running statistic can fit. `IRunningStatistic<TObs, TSelf>`
adds the concrete type of the running statistic, and allows precise cloning and merging.

Every `Fit` has an `UncheckedFit` twin that skips validation and assumes the caller vouched for the
data; it is the faster route for hot loops over already-checked data.

### Abstract Base Class

The abstract class `RunningStatisticBase` implements the `IRunningStatistic<TObs, TSelf>` interface
and provides default implementations when possible.

## Examples

See the `RunningStatistics.Examples` project for more examples.

### Basic Usage

```csharp
using RunningStatistics;

var mean1 = new Mean();
var mean2 = new Mean();
var ecdf = new EmpiricalCdf();

var rng = new Random();
for (var i = 0; i < 1000; i++)
{
    var x = rng.NextDouble();
    
    mean1.Fit(x);
    mean2.Fit(2*x);
    
    ecdf.Fit(x);
}

mean1.Merge(mean2);
var q1 = ecdf.Quantile(0.25);
```

## Credits

Based on the Julia package [OnlineStats.jl](https://github.com/joshday/OnlineStats.jl)
by [Josh Day](https://github.com/joshday).
