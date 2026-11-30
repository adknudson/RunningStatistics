using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.Gamma;

public partial class TestGamma
{
    [Fact]
    public void EmptyGamma_PropertiesAreCorrect()
    {
        var gamma = new RunningStatistics.Gamma();
        Assert.Equal(0, gamma.Nobs);
        Assert.True(double.IsNaN(gamma.Mean));
        Assert.True(double.IsNaN(gamma.Alpha));
        Assert.True(double.IsNaN(gamma.Theta));
    }

    [Fact]
    public void FitOneObservation_PropertiesAreCorrect()
    {
        var gamma = new RunningStatistics.Gamma();
        gamma.Fit(2.5);

        Assert.Equal(1, gamma.Nobs);
        Assert.True(PropertyHelpers.Within(2.5, gamma.Mean, 1e-12),
                    PropertyHelpers.Describe("mean of the single fit", 2.5, gamma.Mean));
        Assert.True(double.IsNaN(gamma.Alpha), "one observation is a location, not a spread");
        Assert.True(double.IsNaN(gamma.Theta));
    }

    [Fact]
    public void FitThreeObservations_PropertiesAreCorrect()
    {
        // The stream one, two and three has mean two and logarithm mean (ln 1 + ln 2 +
        // ln 3) / 3, so the reference shape solves log(a) - psi(a) against that ratio and
        // the scale is the mean over the shape. The probe of 2026-11-29 measured this
        // solve's agreement with Math.NET's digamma at a relative 1e-15 and better.
        var gamma = new RunningStatistics.Gamma();
        gamma.Fit(1.0);
        gamma.Fit(2.0);
        gamma.Fit(3.0);

        Assert.Equal(3, gamma.Nobs);
        Assert.Equal(2.0, gamma.Mean);

        var xs = new List<double> { 1.0, 2.0, 3.0 };
        var alpha = ShapeReference(GapOf(xs));
        Assert.True(PropertyHelpers.Within(alpha, gamma.Alpha, 1e-10),
                    PropertyHelpers.Describe("shape of the 1-2-3 stream", alpha, gamma.Alpha));
        Assert.True(PropertyHelpers.Within(2.0 / alpha, gamma.Theta, 1e-10),
                    PropertyHelpers.Describe("scale of the 1-2-3 stream", 2.0 / alpha, gamma.Theta));
        Assert.True(PropertyHelpers.Within(gamma.Mean, gamma.Alpha * gamma.Theta, 1e-12),
                    PropertyHelpers.Describe("state identity mean = alpha * theta", gamma.Mean, gamma.Alpha * gamma.Theta));
    }

    [Fact]
    public void Reset_PropertiesAreCorrect()
    {
        var gamma = new RunningStatistics.Gamma();
        gamma.Fit(2.0);
        gamma.Fit(3.0);
        gamma.Fit(5.0);

        // pre-conditions
        Assert.Equal(3, gamma.Nobs);
        Assert.True(gamma.Alpha > 0.0 && double.IsFinite(gamma.Alpha), "the fitted shape is a finite positive number");

        gamma.Reset();

        // post-conditions
        Assert.Equal(0, gamma.Nobs);
        Assert.True(double.IsNaN(gamma.Mean));
        Assert.True(double.IsNaN(gamma.Alpha));
        Assert.True(double.IsNaN(gamma.Theta));
    }

    [Fact]
    public void Clone_PreservesState()
    {
        var source = new RunningStatistics.Gamma();
        source.Fit(1.5);
        source.Fit(2.5);
        source.Fit(4.0);
        source.Fit(0.75);

        var clone = source.Clone();
        Assert.Equal(source.Nobs, clone.Nobs);
        Assert.Equal(source.Mean, clone.Mean);
        Assert.Equal(source.Alpha, clone.Alpha);
        Assert.Equal(source.Theta, clone.Theta);
    }
}
