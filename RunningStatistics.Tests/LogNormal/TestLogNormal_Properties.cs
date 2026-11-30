using System;
using Xunit;

namespace RunningStatistics.Tests.LogNormal;

public partial class TestLogNormal
{
    [Fact]
    public void EmptyLogNormal_PropertiesAreCorrect()
    {
        var logNormal = new RunningStatistics.LogNormal();
        Assert.Equal(0, logNormal.Nobs);
        Assert.Equal(double.NaN, logNormal.Mu);
        Assert.Equal(double.NaN, logNormal.Sigma);
    }

    [Fact]
    public void FitOneObservation_PropertiesAreCorrect()
    {
        var logNormal = new RunningStatistics.LogNormal();
        logNormal.Fit(1.0);

        Assert.Equal(1, logNormal.Nobs);
        Assert.Equal(0.0, logNormal.Mu);
        Assert.Equal(double.NaN, logNormal.Sigma);
    }

    [Fact]
    public void FitTwoObservations_PropertiesAreCorrect()
    {
        // The logarithms of Math.Exp(1.0) and Math.Exp(3.0) are one and three up to a rounding
        // at each value's logarithm, so the mean is two and the sample standard deviation of the
        // pair is the square root of two.
        var logNormal = new RunningStatistics.LogNormal();
        logNormal.Fit(Math.Exp(1.0));
        logNormal.Fit(Math.Exp(3.0));

        Assert.Equal(2, logNormal.Nobs);
        Assert.True(PropertyHelpers.Within(2.0, logNormal.Mu, 1e-12),
                    PropertyHelpers.Describe("mean of the logarithm pair", 2.0, logNormal.Mu));
        Assert.True(PropertyHelpers.Within(Math.Sqrt(2.0), logNormal.Sigma, 1e-12),
                    PropertyHelpers.Describe("sample standard deviation of the pair", Math.Sqrt(2.0), logNormal.Sigma));
    }

    [Fact]
    public void FitMultipleObservations_PropertiesAreCorrect()
    {
        // The logarithms of exp(-1), 1 and exp(1) are -1, 0 and 1 up to a rounding at each value,
        // so the fitted parameters land on the mean zero and the sample standard deviation one.
        var logNormal = new RunningStatistics.LogNormal();
        logNormal.Fit([Math.Exp(-1.0), 1.0, Math.Exp(1.0)]);

        Assert.Equal(3, logNormal.Nobs);
        Assert.True(PropertyHelpers.Within(0.0, logNormal.Mu, 1e-12),
                    PropertyHelpers.Describe("mean of the logarithm triple", 0.0, logNormal.Mu));
        Assert.True(PropertyHelpers.Within(1.0, logNormal.Sigma, 1e-12),
                    PropertyHelpers.Describe("sample standard deviation of the triple", 1.0, logNormal.Sigma));
    }

    [Fact]
    public void Reset_PropertiesAreCorrect()
    {
        var logNormal = new RunningStatistics.LogNormal();
        logNormal.Fit(Math.Exp(1.0));
        logNormal.Fit(Math.Exp(2.0));

        // pre-conditions
        Assert.Equal(2, logNormal.Nobs);
        Assert.True(PropertyHelpers.Within(1.5, logNormal.Mu, 1e-12),
                    PropertyHelpers.Describe("mean of the logarithm pair", 1.5, logNormal.Mu));
        Assert.True(PropertyHelpers.Within(Math.Sqrt(0.5), logNormal.Sigma, 1e-12),
                    PropertyHelpers.Describe("sample standard deviation of the pair", Math.Sqrt(0.5), logNormal.Sigma));

        logNormal.Reset();

        // post-conditions
        Assert.Equal(0, logNormal.Nobs);
        Assert.Equal(double.NaN, logNormal.Mu);
        Assert.Equal(double.NaN, logNormal.Sigma);
    }
}
