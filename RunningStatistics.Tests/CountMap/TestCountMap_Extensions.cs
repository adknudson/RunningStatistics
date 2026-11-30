using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.CountMap;

public partial class TestCountMap
{
    [Fact]
    public void Sum_ReturnsCorrectSum()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(11, countMap.Sum());
    }

    [Fact]
    public void Mean_ReturnsCorrectMean()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(1.833, countMap.Mean(), 3);
    }

    [Fact]
    public void Variance_ReturnsBiasCorrectedVariance()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.567, countMap.Variance(), 3);
    }

    // The Moments limit: the corrected variance needs two observations, the uncorrected
    // one needs one. The extension widens to double, so every observation kind answers
    // NaN below the limit, decimal and MyNum included.
    [Fact]
    public void Variance_AreNaNWhenFewerThanTwoObservations()
    {
        var empty = new CountMap<double>();
        Assert.True(double.IsNaN(empty.Variance()));
        Assert.True(double.IsNaN(empty.Variance(false)));
        Assert.True(double.IsNaN(empty.StandardDeviation()));

        var single = new CountMap<double>();
        single.Fit(5, 1);
        Assert.True(double.IsNaN(single.Variance()));
        Assert.Equal(0.0, single.Variance(false));
    }

    [Fact]
    public void Variance_IsNaNWhenFewerThanTwoObservationsForDecimal()
    {
        var singleDec = new CountMap<decimal>();
        singleDec.Fit(5, 1);
        Assert.True(double.IsNaN(singleDec.Variance()));
    }

    [Fact]
    public void StdDev_ReturnsCorrectStandardDeviation_Int()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.753, countMap.StandardDeviation(), 3);
    }
    
    [Fact]
    public void StdDev_ReturnsCorrectStandardDeviation_Long()
    {
        var countMap = new CountMap<long>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.753, countMap.StandardDeviation(), 3);
    }
    
    [Fact]
    public void StdDev_ReturnsCorrectStandardDeviation_Double()
    {
        var countMap = new CountMap<double>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.753, countMap.StandardDeviation(), 3);
    }
    
    [Fact]
    public void StdDev_ReturnsCorrectStandardDeviationWithMean_Int()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.753, countMap.StandardDeviation(), 3);
    }
    
    [Fact]
    public void StdDev_ReturnsCorrectStandardDeviationWithMean_Long()
    {
        var countMap = new CountMap<long>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.753, countMap.StandardDeviation(), 3);
    }
    
    [Fact]
    public void StdDev_ReturnsCorrectStandardDeviationWithMean_Double()
    {
        var countMap = new CountMap<double>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.753, countMap.StandardDeviation(), 3);
    }

    [Fact]
    public void Skewness_ReturnsCorrectSkewness()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.228, countMap.Skewness(), 3);
    }

    // Sample skewness answers from three observations up, and sample kurtosis from four
    // up; below those limits both return NaN, matching the Moments convention.
    [Fact]
    public void Skewness_Nbelow3IsNaN()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 1);
        countMap.Fit(2, 1);

        Assert.Equal(double.NaN, countMap.Skewness());

        countMap.Fit(4, 1);
        Assert.True(!double.IsNaN(countMap.Skewness()));
    }

    [Fact]
    public void Kurtosis_Nbelow4IsNaN()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 1);
        countMap.Fit(2, 1);
        countMap.Fit(4, 1);

        Assert.Equal(double.NaN, countMap.Kurtosis());

        countMap.Fit(8, 1);
        Assert.True(!double.IsNaN(countMap.Kurtosis()));
    }

    // Zero spread: Moments guards m2 <= 0, so a constant map answers NaN for skewness
    // and kurtosis, and a map that has spread answers a number.
    [Fact]
    public void SkewnessAndKurtosis_AreNaNForConstantData()
    {
        var constant = new CountMap<double>();
        constant.Fit(5, 4);

        Assert.True(double.IsNaN(constant.Skewness()));
        Assert.True(double.IsNaN(constant.Kurtosis()));

        var spread = new CountMap<double>();
        spread.Fit(1, 2);
        spread.Fit(2, 3);
        spread.Fit(3, 1);
        Assert.True(!double.IsNaN(spread.Skewness()));
        Assert.True(!double.IsNaN(spread.Kurtosis()));
    }

    [Fact]
    public void Kurtosis_ReturnsCorrectKurtosis()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(2.107, countMap.Kurtosis(), 3);
    }

    [Fact]
    public void ExcessKurtosis_ReturnsCorrectExcessKurtosis()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(-0.893, countMap.ExcessKurtosis(), 3);
    }

    // The decimal overloads reuse the int data, so the expected values match the
    // int facts to the same three digits; variance alone stays a decimal.
    [Fact]
    public void Variance_ReturnsCorrectVarianceForDecimal()
    {
        var countMap = new CountMap<decimal>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.567, countMap.Variance(), 3);
    }

    [Fact]
    public void StdDev_ReturnsCorrectStandardDeviationForDecimal()
    {
        var countMap = new CountMap<decimal>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.753, countMap.StandardDeviation(), 3);
    }

    [Fact]
    public void Skewness_ReturnsCorrectSkewnessForDecimal()
    {
        var countMap = new CountMap<decimal>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(0.228, countMap.Skewness(), 3);
    }

    [Fact]
    public void Kurtosis_ReturnsCorrectKurtosisForDecimal()
    {
        var countMap = new CountMap<decimal>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(2.107, countMap.Kurtosis(), 3);
    }

    [Fact]
    public void ExcessKurtosis_ReturnsCorrectExcessKurtosisForDecimal()
    {
        var countMap = new CountMap<decimal>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(-0.893, countMap.ExcessKurtosis(), 3);
    }
    
    [Fact]
    public void MinKey_ReturnsMinimumKeyForMyNum()
    {
        var countMap = new CountMap<MyNum>();
        countMap.Fit(new MyNum(1), 2);
        countMap.Fit(new MyNum(2), 3);
        countMap.Fit(new MyNum(3), 1);

        Assert.Equal(new MyNum(1), countMap.MinKey);
    }

    [Fact]
    public void MaxKey_ReturnsMaximumKeyForMyNum()
    {
        var countMap = new CountMap<MyNum>();
        countMap.Fit(new MyNum(1), 2);
        countMap.Fit(new MyNum(2), 3);
        countMap.Fit(new MyNum(3), 1);

        Assert.Equal(new MyNum(3), countMap.MaxKey);
    }

    [Fact]
    public void Sum_ReturnsCorrectSumForMyNum()
    {
        var countMap = new CountMap<MyNum>();
        countMap.Fit(new MyNum(1), 2);
        countMap.Fit(new MyNum(2), 3);
        countMap.Fit(new MyNum(3), 1);

        Assert.Equal(new MyNum(11), countMap.Sum());
    }

    [Fact]
    public void Mode_ReturnsObservationWithHighestCount()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);

        Assert.Equal(2, countMap.Mode);
    }
    
    // Tie rule, part one: keys 3 and 7 share the highest count 5. The map breaks the tie by
    // key order with the default comparer, so the smaller key 3 wins. The second map holds the
    // same keys and counts fitted in another order; it must report the same mode, because the
    // readout no longer depends on the dictionary's iteration order.
    [Fact]
    public void Mode_TieSmallestKeyWins_FitOrderIndependent()
    {
        var first = new CountMap<int>();
        first.Fit(7, 5);
        first.Fit(3, 5);
        first.Fit(1, 2);
        var second = new CountMap<int>();
        second.Fit(1, 2);
        second.Fit(3, 5);
        second.Fit(7, 5);

        Assert.Equal(3, first.Mode);
        Assert.Equal(3, second.Mode);
    }
    
    // Tie rule, part two: the map's own comparer decides which tied key wins. Under the
    // reversed ordering the larger integer sorts smaller, so the same 3-vs-7 tie now answers 7.
    [Fact]
    public void Mode_TieFollowsMapComparer()
    {
        var comparer = Comparer<int>.Create((x, y) => Comparer<int>.Default.Compare(y, x));
        var countMap = new CountMap<int>(comparer);
        countMap.Fit(7, 5);
        countMap.Fit(3, 5);

        Assert.Equal(7, countMap.Mode);
    }
    
    // An empty map has no mode. The readout throws KeyNotFoundException, the generic-key
    // counterpart of the NaN readouts on numeric statistics.
    [Fact]
    public void Mode_ThrowsKeyNotFound_WhenEmpty()
    {
        var countMap = new CountMap<int>();

        Assert.Throws<KeyNotFoundException>(() => countMap.Mode);
    }
    
    // The CDF at a fitted key counts that key's own observations: keys 1, 3 and 7 hold counts
    // 2, 5 and 3 of ten observations, so at key 3 the cumulative share is (2 + 5) / 10. Below
    // the minimum nothing has accumulated yet, and at the maximum the whole sample has.
    [Fact]
    public void Cdf_ReturnsCumulativeShareAtOrBelowKey()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(3, 5);
        countMap.Fit(7, 3);

        Assert.Equal(0.7, countMap.Cdf(3), 10);
        Assert.True(countMap.Cdf(0) == 0.0);
        Assert.Equal(1.0, countMap.Cdf(7), 10);
    }
    
    // Point evaluation, not key lookup: key 2 was never fitted, but the key 1 below it has,
    // so the CDF at 2 answers that lower step, 2 / 10.
    [Fact]
    public void Cdf_EvaluatesUnfittedKeysAgainstFittedOnes()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(3, 5);
        countMap.Fit(7, 3);

        Assert.Equal(0.2, countMap.Cdf(2), 10);
    }
    
    // The comparer argument decides the ordering the share accumulates under. With the
    // reversed ordering, "at or below 3" means the integers 3 and up, holding 5 + 3 of ten.
    [Fact]
    public void Cdf_FollowsComparerArgument()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(3, 5);
        countMap.Fit(7, 3);

        var reverse = Comparer<int>.Create((x, y) => Comparer<int>.Default.Compare(y, x));
        Assert.Equal(0.8, countMap.Cdf(3, reverse), 10);
    }
    
    // An empty map has no distribution. The readout answers NaN, the convention for the
    // double-valued readouts, not the KeyNotFoundException the key-valued reads throw.
    [Fact]
    public void Cdf_IsNaNWhenEmpty()
    {
        var countMap = new CountMap<int>();

        Assert.True(double.IsNaN(countMap.Cdf(5)));
    }
    
    // The pair follows the generalized-inverse convention the docs advertise: feeding the
    // quantile back through the CDF lands at or above the probability it came from, for
    // every tested p. The identity holds because both reads share one cumulative scan.
    [Fact]
    public void Cdf_QuantileFollowGeneralizedInverse()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(3, 5);
        countMap.Fit(7, 3);

        Assert.True(countMap.Cdf(countMap.Quantile(0.1)) >= 0.1);
        Assert.True(countMap.Cdf(countMap.Quantile(0.5)) >= 0.5);
        Assert.True(countMap.Cdf(countMap.Quantile(0.7)) >= 0.7);
        Assert.True(countMap.Cdf(countMap.Quantile(0.95)) >= 0.95);
    }
    
    [Fact]
    public void Quantile_ReturnsCorrectValues_EvenNumberOfUniqueObs()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 2);
        countMap.Fit(3, 1);
        countMap.Fit(4, 2);
        
        Assert.Equal(1, countMap.Quantile(0.0));
        Assert.Equal(1, countMap.Quantile(0.1));
        Assert.Equal(1, countMap.Quantile(0.2));
        Assert.Equal(2, countMap.Quantile(0.3));
        Assert.Equal(2, countMap.Quantile(0.4));
        Assert.Equal(2, countMap.Quantile(0.5));
        Assert.Equal(3, countMap.Quantile(0.6));
        Assert.Equal(3, countMap.Quantile(0.7));
        Assert.Equal(4, countMap.Quantile(0.8));
        Assert.Equal(4, countMap.Quantile(0.9));
        Assert.Equal(4, countMap.Quantile(1.0));
    }

    [Fact]
    public void Quantile_ReturnsCorrectValues_OddNumberOfUniqueObs()
    {
        var countMap = new CountMap<int>();
        countMap.Fit(1, 2);
        countMap.Fit(2, 3);
        countMap.Fit(3, 1);
        
        Assert.Equal(1, countMap.Quantile(0.00));
        Assert.Equal(1, countMap.Quantile(0.10));
        Assert.Equal(1, countMap.Quantile(0.25));
        Assert.Equal(2, countMap.Quantile(0.35));
        Assert.Equal(2, countMap.Quantile(0.50));
        Assert.Equal(2, countMap.Quantile(0.75));
        Assert.Equal(3, countMap.Quantile(0.85));
        Assert.Equal(3, countMap.Quantile(0.90));
        Assert.Equal(3, countMap.Quantile(0.95));
        Assert.Equal(3, countMap.Quantile(1.00));
    }

    // Tie rule: when p lands exactly on a cumulative frequency, the scan
    // returns the key at which the frequency is reached, on either parity
    // of the unique-key count. The odd-key assertions fail on main, where
    // the odd branch accepted only a frequency strictly greater than p.
    [Fact]
    public void Quantile_ReturnsFirstKeyReachingCumulativeFrequency()
    {
        var evenKeys = new CountMap<int>();
        evenKeys.Fit(1, 1);
        evenKeys.Fit(2, 1);

        Assert.Equal(1, evenKeys.Quantile(0.5));

        var oddKeys = new CountMap<int>();
        oddKeys.Fit(1, 1);
        oddKeys.Fit(2, 1);
        oddKeys.Fit(3, 1);

        Assert.Equal(1, oddKeys.Quantile(1.0 / 3));
        Assert.Equal(2, oddKeys.Quantile(2.0 / 3));
    }
    
    [Fact]
    public void Median_ReturnsCorrectMedianObservation()
    {
        // odd number of observations
        var countMap = new CountMap<int>();
        countMap.Fit(1, 1);
        countMap.Fit(2, 1);
        countMap.Fit(3, 1);

        Assert.Equal(2, countMap.Median);
        
        // with an even number of observations, the median is the first observation at which the
        // cumulative proportion of the sample reaches one half
        countMap.Fit(4, 1);
        Assert.Equal(2, countMap.Median);
    }
}