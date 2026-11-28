using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.Extrema;

public partial class TestExtremaGenericComparableType
{
    [Fact]
    public void FitUpdates_MinAndMaxCorrectlyForMyComparable()
    {
        Extrema<MyComparable> extrema = new();
        extrema.Fit(new MyComparable(5.0m));
        extrema.Fit(new MyComparable(3.0m));
        extrema.Fit(new MyComparable(7.0m));

        Assert.Equal(new MyComparable(3.0m), extrema.Min);
        Assert.Equal(new MyComparable(7.0m), extrema.Max);
    }

    [Fact]
    public void FitUpdates_MinCountAndMaxCountCorrectlyForMyComparable()
    {
        Extrema<MyComparable> extrema = new();
        extrema.Fit(new MyComparable(5.0m));
        extrema.Fit(new MyComparable(3.0m));
        extrema.Fit(new MyComparable(3.0m));
        extrema.Fit(new MyComparable(7.0m));
        extrema.Fit(new MyComparable(7.0m));
        extrema.Fit(new MyComparable(7.0m));

        Assert.Equal(2, extrema.MinCount);
        Assert.Equal(3, extrema.MaxCount);
    }

    [Fact]
    public void FitUpdates_NobsCorrectlyForMyComparable()
    {
        Extrema<MyComparable> extrema = new();
        extrema.Fit(new MyComparable(5.0m));
        extrema.Fit(new MyComparable(3.0m));
        extrema.Fit(new MyComparable(7.0m));

        Assert.Equal(3, extrema.Nobs);
    }
        
    [Fact]
    public void Fit_ExtremeValuesForMyComparable()
    {
        Extrema<MyComparable> extrema = new();
        extrema.Fit(new MyComparable(decimal.MaxValue));
        extrema.Fit(new MyComparable(decimal.MinValue));

        Assert.Equal(new MyComparable(decimal.MinValue), extrema.Min);
        Assert.Equal(new MyComparable(decimal.MaxValue), extrema.Max);
        Assert.Equal(1, extrema.MinCount);
        Assert.Equal(1, extrema.MaxCount);
        Assert.Equal(2, extrema.Nobs);
    }

    [Fact]
    public void MergeEmpty_WithEmptyOther_PropertiesAreCorrect()
    {
        Extrema<MyComparable> a = new();
        Extrema<MyComparable> b = new();
        
        // pre-conditions
        Assert.Equal(0, a.Nobs);
        Assert.Throws<InvalidOperationException>(() => a.Min);
        Assert.Throws<InvalidOperationException>(() => a.Max);
        Assert.Equal(0, a.MinCount);
        Assert.Equal(0, a.MaxCount);
        
        a.Merge(b);
        
        // post-conditions
        Assert.Equal(0, a.Nobs);
        Assert.Throws<InvalidOperationException>(() => a.Min);
        Assert.Throws<InvalidOperationException>(() => a.Max);
        Assert.Equal(0, a.MinCount);
        Assert.Equal(0, a.MaxCount);
    }
    
    [Fact]
    public void MergeEmpty_WithNonEmptyOther_PropertiesAreCorrect()
    {
        Extrema<MyComparable> a = new();
        Extrema<MyComparable> b = new();
        b.Fit(new MyComparable(1.0m));
        b.Fit(new MyComparable(2.0m));
        
        // pre-conditions
        Assert.Equal(0, a.Nobs);
        Assert.Throws<InvalidOperationException>(() => a.Min);
        Assert.Throws<InvalidOperationException>(() => a.Max);
        Assert.Equal(0, a.MinCount);
        Assert.Equal(0, a.MaxCount);

        Assert.Equal(2, b.Nobs);
        Assert.Equal(new MyComparable(1.0m), b.Min);
        Assert.Equal(new MyComparable(2.0m), b.Max);
        Assert.Equal(1, b.MinCount);
        Assert.Equal(1, b.MaxCount);
        
        a.Merge(b);
        
        // post-conditions
        Assert.Equal(2, a.Nobs);
        Assert.Equal(new MyComparable(1.0m), a.Min);
        Assert.Equal(new MyComparable(2.0m), a.Max);
        Assert.Equal(1, a.MinCount);
        Assert.Equal(1, a.MaxCount);
    }
    
    [Fact]
    public void MergeNonEmpty_WithEmptyOther_PropertiesAreCorrect()
    {
        Extrema<MyComparable> a = new();
        a.Fit(new MyComparable(1.0m));
        a.Fit(new MyComparable(2.0m));
        Extrema<MyComparable> b = new();
        
        // pre-conditions
        Assert.Equal(2, a.Nobs);
        Assert.Equal(new MyComparable(1.0m), a.Min);
        Assert.Equal(new MyComparable(2.0m), a.Max);
        Assert.Equal(1, a.MinCount);
        Assert.Equal(1, a.MaxCount);
        
        Assert.Equal(0, b.Nobs);
        Assert.Throws<InvalidOperationException>(() => b.Min);
        Assert.Throws<InvalidOperationException>(() => b.Max);
        Assert.Equal(0, b.MinCount);
        Assert.Equal(0, b.MaxCount);
        
        a.Merge(b);
        
        // post-conditions
        Assert.Equal(2, a.Nobs);
        Assert.Equal(new MyComparable(1.0m), a.Min);
        Assert.Equal(new MyComparable(2.0m), a.Max);
        Assert.Equal(1, a.MinCount);
        Assert.Equal(1, a.MaxCount);
    }

    [Fact]
    public void Merge_CombinesMinAndMaxCorrectlyForMyComparable()
    {
        Extrema<MyComparable> a = new();
        a.Fit(new MyComparable(1.0m));
        a.Fit(new MyComparable(2.0m));

        Extrema<MyComparable> b = new();
        b.Fit(new MyComparable(0.5m));
        b.Fit(new MyComparable(3.0m));

        a.Merge(b);

        Assert.Equal(new MyComparable(0.5m), a.Min);
        Assert.Equal(new MyComparable(3.0m), a.Max);
    }

    [Fact]
    public void Merge_CombinesMinCountAndMaxCountCorrectlyForMyComparable()
    {
        Extrema<MyComparable> a = new();
        a.Fit(new MyComparable(1.0m));
        a.Fit(new MyComparable(1.0m));
        a.Fit(new MyComparable(2.0m));

        Extrema<MyComparable> b = new();
        b.Fit(new MyComparable(1.0m));
        b.Fit(new MyComparable(3.0m));
        b.Fit(new MyComparable(3.0m));

        a.Merge(b);

        Assert.Equal(3, a.MinCount);
        Assert.Equal(2, a.MaxCount);
    }

    [Fact]
    public void Merge_CombinesNobsCorrectlyForMyComparable()
    {
        Extrema<MyComparable> a = new();
        a.Fit(new MyComparable(1.0m));
        a.Fit(new MyComparable(2.0m));

        Extrema<MyComparable> b = new();
        b.Fit(new MyComparable(0.5m));
        b.Fit(new MyComparable(3.0m));

        a.Merge(b);

        Assert.Equal(4, a.Nobs);
    }

    [Fact]
    public void TryGetMinAndTryGetMax_ResolveTheThrowingAccessorsForMyComparable()
    {
        Extrema<MyComparable> extrema = new();

        // Empty readouts: Min and Max throw, so the Try reads are the non-throwing way to
        // ask. They report false and the out reference stays at the type default.
        Assert.False(extrema.TryGetMin(out var _));
        Assert.False(extrema.TryGetMax(out var _));

        extrema.Fit(new MyComparable(3.0m));
        extrema.Fit(new MyComparable(7.0m));

        Assert.True(extrema.TryGetMin(out var min));
        Assert.True(extrema.TryGetMax(out var max));
        Assert.Equal(new MyComparable(3.0m), min);
        Assert.Equal(new MyComparable(7.0m), max);
        Assert.Equal(min, extrema.Min);
        Assert.Equal(max, extrema.Max);
    }

    // The bug this gate guards: CloneEmpty() built a bare Extrema<TObs>(), so a statistic
    // built with an injected comparer lost that ordering on every route passing through
    // CloneEmpty. The fold route RunningStatisticBase.Fit(IEnumerable) folds values into
    // CloneEmpty() first, so the copy computed its extremes with the default comparer and
    // the merge handed those wrong extremes to the receiver. Clone() and a direct
    // CloneEmpty() fit carry the same lost comparer. A descending comparer makes the two
    // orderings pick different extremes from the same numbers, so each readout names the
    // failure directly instead of hiding a tie.
    [Fact]
    public void Gate_GeneratedExtremaComparerSurvivesFoldCloneAndCloneEmptyRoutes()
    {
        Extrema<int> extrema = new(new DescendingIntComparer());

        extrema.Fit([1, 2, 3]);
        // The fold route runs the injected comparer on the copy before the merge reaches
        // the receiver, so the descending extremes must survive that copy.
        Assert.Equal(3, extrema.Min);
        Assert.Equal(1, extrema.Max);
        Assert.Equal(1, extrema.MinCount);
        Assert.Equal(1, extrema.MaxCount);
        Assert.Equal(3, extrema.Nobs);

        var copy = extrema.Clone();
        copy.Fit(4);
        // Clone runs through CloneEmpty too, so the copy must still order descending:
        // the largest number is the minimum under this comparer.
        Assert.Equal(4, copy.Min);
        Assert.Equal(1, copy.Max);
        Assert.Equal(4, copy.Nobs);

        var blank = extrema.CloneEmpty();
        Assert.Equal(0, blank.Nobs);
        blank.Fit([5, 6]);
        Assert.Equal(6, blank.Min);
        Assert.Equal(5, blank.Max);
    }

    internal sealed class DescendingIntComparer : IComparer<int>
    {
        // Reversing the int ordering is the cheapest way to make the default comparer and
        // the injected one disagree about the same set of numbers.
        public int Compare(int a, int b) => b.CompareTo(a);
    }

    // Null-collection rejection lives in AbstractRunningStatsTest.FitNullCollections_ThrowsStateUntouched.
}