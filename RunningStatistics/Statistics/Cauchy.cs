using System;

namespace RunningStatistics;

/// <summary>
/// Fits a Cauchy distribution to a stream of observations. The fitted location is the
/// median, and the fitted scale is half the interquartile range.
/// </summary>
/// <remarks>
/// A Cauchy stream has no finite mean, so the fit reads order statistics instead of
/// moments. It combines <see cref="EmpiricalCdf"/> with three quantiles: p = 0.25,
/// p = 0.5 and p = 0.75.
///
/// The estimates need at least one full flush of observations. Below the bin count the
/// numeric readouts report <see cref="double.NaN"/>, and <see cref="Pdf" />,
/// <see cref="Cdf" /> and <see cref="Quantile" /> carry that NaN through. A constant
/// stream reads a scale of zero.
///
/// <see cref="Merge" /> follows <see cref="EmpiricalCdf" />: the two statistics must
/// share a bin count. <see cref="InexactMerge" /> is the opt-in route when they do not.
/// </remarks>
public sealed class Cauchy : RunningStatisticBase<double, Cauchy>
{
    private readonly EmpiricalCdf _cdf;

    /// <summary>
    /// Creates a fitted Cauchy distribution.
    /// </summary>
    /// <param name="numBins">The number of bins the order statistics use. Must be >= 2.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="numBins"/> is less than 2.</exception>
    public Cauchy(int numBins = 200)
    {
        _cdf = new EmpiricalCdf(numBins);
    }

    public override long Nobs => _cdf.Nobs;

    /// <summary>
    /// Gets the number of bins the binned order statistics use.
    /// </summary>
    public int NumBins => _cdf.NumBins;

    /// <summary>
    /// Gets the fitted location: the median. NaN until the observation count reaches the
    /// bin count.
    /// </summary>
    public double Location => _cdf.Median;

    /// <summary>
    /// Gets the fitted scale: half the distance between the 0.75 and 0.25 quantiles.
    /// NaN until the observation count reaches the bin count.
    /// </summary>
    public double Scale => (_cdf.Quantile(0.75) - _cdf.Quantile(0.25)) * 0.5;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is NaN or infinity.
    /// </exception>
    public override void Fit(double value)
    {
        Require.Finite(value);
        _cdf.UncheckedFit(value);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(double value)
    {
        _cdf.UncheckedFit(value);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is NaN or infinity.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="count"/> is negative.
    /// </exception>
    public override void Fit(double value, long count)
    {
        Require.Finite(value);
        Require.NonNegative(count);
        if (count == 0) return;
        _cdf.UncheckedFit(value, count);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(double value, long count)
    {
        _cdf.UncheckedFit(value, count);
    }

    public override void Reset()
    {
        _cdf.Reset();
    }

    public override Cauchy CloneEmpty() => new(NumBins);

    /// <summary>
    /// Merges another fitted Cauchy into this one.
    /// </summary>
    /// <param name="cauchy">The other fitted Cauchy to merge in. Its bin count must
    /// match this one's.</param>
    /// <remarks>
    /// The merge delegates to the carried <see cref="EmpiricalCdf" />. The two statistics
    /// must share a bin count; otherwise the merge throws and leaves this object unchanged.
    /// Use <see cref="InexactMerge" /> to combine Cauchys of different sizes.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Thrown when the other fitted Cauchy has a different number of bins.
    /// This fitted Cauchy keeps its state when the merge throws.
    /// </exception>
    public override void Merge(Cauchy cauchy)
    {
        // The shape check names this class in the message the user sees, then the
        // carried empirical CDF re-checks the same pair before touching any state.
        if (NumBins != cauchy.NumBins)
        {
            throw new ArgumentException($"The two {nameof(Cauchy)} objects must have the same batch size. " +
                                        $"Got {NumBins} and {cauchy.NumBins}.");
        }

        _cdf.Merge(cauchy._cdf);
    }

    /// <summary>
    /// Merges another fitted Cauchy into this one, approximating the other's distribution
    /// on this one's bin grid when the bin counts differ.
    /// </summary>
    /// <param name="cauchy">The other fitted Cauchy to merge in. It may have any
    /// number of bins.</param>
    /// <remarks>
    /// Same bin count: this method merges exactly like <see cref="Merge" />.
    ///
    /// Different bin counts: the other's quantile curve is sampled at this object's bin
    /// positions and blended in. The observation counts stay exact. The other's
    /// distribution is approximate.
    /// </remarks>
    public void InexactMerge(Cauchy cauchy)
    {
        _cdf.InexactMerge(cauchy._cdf);
    }

    /// <summary>
    /// Gets the probability density of the fitted distribution at a value.
    /// </summary>
    /// <remarks>
    /// Below a full flush of observations the parameters are undefined, and the readout
    /// follows their NaN. A fitted scale of zero reads NaN everywhere.
    /// </remarks>
    public double Pdf(double x)
    {
        // Read both parameters once: each getter carries a virtual count read, and the
        // NaN convention for too-few-observations propagates through the arithmetic below.
        var location = Location;
        var scale = Scale;
        var d = (x - location) / scale;
        return 1 / (Math.PI * scale * (1 + d * d));
    }

    /// <summary>
    /// Gets the probability that an observation is at or below a value.
    /// </summary>
    /// <remarks>
    /// Below a full flush of observations the parameters are undefined, and the readout
    /// follows their NaN.
    /// </remarks>
    public double Cdf(double x)
    {
        return 0.5 + Math.Atan((x - Location) / Scale) / Math.PI;
    }

    /// <summary>
    /// Gets the value below which the given fraction of the distribution lies.
    /// </summary>
    /// <remarks>
    /// The endpoints p = 0 and p = 1 read huge finite values, not infinity, because π is
    /// not exactly representable. Below a full flush of observations the parameters are
    /// undefined, and the readout follows their NaN.
    /// </remarks>
    /// <param name="p">The probability to compute the quantile for.</param>
    /// <returns>The quantile value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">If <paramref name="p"/> is not
    /// in the interval [0, 1].</exception>
    public double Quantile(double p)
    {
        Require.ValidProbability(p);
        var location = Location;
        var scale = Scale;
        return location + scale * Math.Tan(Math.PI * (p - 0.5));
    }

    public override string ToString() => base.ToString() + $" | NumBins={NumBins}, x₀={Location}, γ={Scale}";
}
