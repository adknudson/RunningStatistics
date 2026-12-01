using System;

namespace RunningStatistics;

/// <summary>
/// Represents a running statistic that fits a Cauchy distribution to a stream of observations.
/// The fitted location is the median, and the fitted scale is half the interquartile range.
/// </summary>
/// <remarks>
/// A Cauchy distribution with location x₀ and scale γ has quantile function
/// x₀ + γ · tan(π(p − 0.5)), so a fit can read its two parameters from order statistics
/// instead of moments — and moments are the wrong tool here, since a Cauchy stream has no
/// finite mean. This statistic composes <see cref="EmpiricalCdf"/>, the library's binned
/// order-statistics engine, and reads three quantiles off it: p = 0.25, p = 0.5 and p = 0.75.
///
/// The quantile constants turn the spread into a scale estimate. The 0.75 quantile sits at
/// x₀ + γ · tan(π · 0.25) and the 0.25 quantile at x₀ + γ · tan(−π · 0.25); both constants
/// are ±1, so the quartiles sit one scale above and one scale below the location. Half the
/// distance between them is therefore an estimate of the scale. That symmetric average is
/// steadier than either one-sided estimate (Q(0.75) − x₀) / 1 alone, because one quantile
/// estimate carries its own sampling noise and the average of the symmetric pair cancels
/// some of it. This is the estimator <c>OnlineStats.jl</c>'s <c>FitCauchy</c> uses: it
/// estimates location from the median and scale from the half interquartile range.
///
/// Because the readouts only read quantiles and differences of quantiles, the state never
/// squares a value: a stream sitting near 1e100 fits and reads back its parameters, where a
/// moments-based estimator would square observations and overflow.
///
/// The estimates need every bin filled by at least one full flush of observations, the same
/// precondition <see cref="EmpiricalCdf"/> documents: while the number of observations is
/// below the bin count, the numeric readouts report <see cref="double.NaN"/>, and the
/// surface readouts <see cref="Pdf" />, <see cref="Cdf" /> and <see cref="Quantile" />
/// follow that NaN through arithmetic instead of throwing, the convention the other
/// distribution classes use.
///
/// Merge follows <see cref="EmpiricalCdf"/>'s policy exactly, since this class delegates the
/// merge to the empirical CDF it carries: an exact <see cref="Merge" /> works only when both
/// statistics share a bin count and throws otherwise, and <see cref="InexactMerge" /> is the
/// opt-in route for a pair whose bin counts differ.
/// </remarks>
public sealed class Cauchy : RunningStatisticBase<double, Cauchy>
{
    private readonly EmpiricalCdf _cdf;

    /// <summary>
    /// Initializes a new instance of the <see cref="Cauchy"/> class with the specified number of bins.
    /// </summary>
    /// <param name="numBins">The number of bins the binned order statistics use. Must be >= 2.</param>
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
    /// Gets the fitted location of the distribution: the median of the empirical CDF.
    /// Returns <see cref="double.NaN"/> while the number of observations is below the bin
    /// count, the same undefined-readout value the other numeric readouts use.
    /// </summary>
    public double Location => _cdf.Median;

    /// <summary>
    /// Gets the fitted scale of the distribution: half the distance between the 0.75 and
    /// the 0.25 quantiles. Both quartiles sit one scale off the location because the
    /// quantile constants tan(±π/4) are ±1, so the half distance estimates the scale
    /// itself. Returns <see cref="double.NaN"/> while the number of observations is below
    /// the bin count; a constant stream reads zero.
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
    /// Merges another fitted Cauchy into this fitted Cauchy.
    /// </summary>
    /// <param name="cauchy">The other fitted Cauchy to merge in. Its bin count must
    /// match this fitted Cauchy's.</param>
    /// <remarks>
    /// The merge delegates to the carried <see cref="EmpiricalCdf" />, so it follows that
    /// class's policy exactly. The merge works only when the two statistics share a bin
    /// count: the merge then blends the matching bins and replays the source's unflushed
    /// tail, and the result stays exact.
    ///
    /// When the bin counts differ, the merge throws and leaves this fitted Cauchy
    /// unchanged. An incompatible merge is an error, not a silent approximation. A caller
    /// who wants to combine two fitted Cauchys of different sizes should use
    /// <see cref="InexactMerge" /> instead, which resamples the source's quantile curve
    /// onto this object's bin grid.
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
    /// Merges another fitted Cauchy into this fitted Cauchy, approximating the other's
    /// distribution on this fitted Cauchy's bin grid when the two bin counts differ.
    /// </summary>
    /// <param name="cauchy">The other fitted Cauchy to merge in. It may have any
    /// number of bins.</param>
    /// <remarks>
    /// Same bin count: this method merges exactly like <see cref="Merge" />, so the exact
    /// path pays nothing for the approximation.
    ///
    /// Different bin counts: the other's bins cannot be blended one for one, so the method
    /// reads the other's quantile curve instead. That curve is sampled at this object's
    /// own bin positions and blended in, and the other's unflushed raw tail is replayed
    /// through this object's own buffer and flush, exactly as <see cref="EmpiricalCdf" />
    /// does. What stays exact: the observation counts, and this object's own bins, which
    /// carry their own history untouched by the resampling. What is approximate: the
    /// other's distribution, because its quantile curve is only known at this object's
    /// bin positions.
    /// </remarks>
    public void InexactMerge(Cauchy cauchy)
    {
        _cdf.InexactMerge(cauchy._cdf);
    }

    /// <summary>
    /// Computes the probability density function (PDF) for a given value.
    /// </summary>
    /// <remarks>
    /// The density is 1 / (γ · π · (1 + ((x − x₀) / γ)²)) at the fitted parameters. Below a
    /// full flush of observations the parameters are undefined and the readout follows their
    /// NaN. A degenerate fitted scale of zero reads NaN everywhere: the density then lives
    /// on a single point with no width to spread.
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
    /// Computes the cumulative distribution function (CDF) for a given value.
    /// </summary>
    /// <remarks>
    /// The Cauchy CDF is 0.5 + atan((x − x₀) / γ) / π. At plus and minus infinity the
    /// arctangent reaches ±π/2 and the readout reaches 1 and 0; below a full flush of
    /// observations the parameters are undefined and the readout follows their NaN.
    /// </remarks>
    public double Cdf(double x)
    {
        return 0.5 + Math.Atan((x - Location) / Scale) / Math.PI;
    }

    /// <summary>
    /// Computes the quantile function for a given probability.
    /// </summary>
    /// <remarks>
    /// The Cauchy quantile function is x₀ + γ · tan(π(p − 0.5)), the inverse of the CDF
    /// above. The endpoints p = 0 and p = 1 sit at the support's infinite ends: the tangent
    /// of ±π/2 rounds to a huge finite number because π is not exactly representable, so
    /// the endpoints read huge finite values rather than infinity. Below a full flush of
    /// observations the parameters are undefined and the readout follows their NaN.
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
