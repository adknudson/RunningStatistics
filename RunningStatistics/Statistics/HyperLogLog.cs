using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// Estimates the number of distinct observations fitted. The sketch holds a fixed array of
/// registers, so its state never grows. With precision p the estimate's relative standard
/// error is about 1.04 / sqrt(2^p).
/// </summary>
/// <remarks>
/// A HyperLogLog sketch (Flajolet et al.). Each observation hashes to a register, and the
/// register keeps the longest run of leading zeros seen there.
///
/// A merge takes the maximum register by register, so both sketches must share a precision.
///
/// The built-in hash of a number is often close to identity, which can make the estimate read
/// distinct values as repeats. Pass your own hash when that matters.
/// </remarks>
public sealed class HyperLogLog<TObs> : RunningStatisticBase<TObs, HyperLogLog<TObs>>
    where TObs : notnull
{
    private readonly byte[] _registers;
    private readonly int _precision;
    private long _nobs;
    private readonly Func<TObs, ulong> _hasher;

    /// <summary>
    /// The smallest precision allowed.
    /// </summary>
    private const int MinPrecision = 4;

    /// <summary>
    /// The largest precision allowed.
    /// </summary>
    private const int MaxPrecision = 18;

    /// <summary>
    /// The precision of the default constructor.
    /// </summary>
    private const int DefaultPrecision = 14;

    /// <summary>
    /// The scale constant the estimator uses at every precision.
    /// </summary>
    private const double AlphaInfinity = 0.5 / 0.69314718055994531;


    /// <summary>
    /// Creates an estimator with the default precision.
    /// </summary>
    public HyperLogLog()
    {
        _precision = DefaultPrecision;
        _hasher = DefaultHash;
        _registers = new byte[1 << _precision];
    }

    /// <summary>
    /// Creates an estimator with the given precision.
    /// </summary>
    /// <param name="precision">Number of address bits: the register count is 2^precision.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="precision"/> is outside 4 to 18.
    /// </exception>
    public HyperLogLog(int precision)
    {
        _precision = CheckedPrecision(precision);
        _hasher = DefaultHash;
        _registers = new byte[1 << _precision];
    }

    /// <summary>
    /// Creates an estimator with the default precision and a caller-supplied hash.
    /// </summary>
    /// <param name="hasher">
    /// A 64-bit hash for the observation type. It must agree with the hashes of any
    /// estimator this one is merged with.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="hasher"/> is null.</exception>
    public HyperLogLog(Func<TObs, ulong> hasher)
    {
        Require.NotNull(hasher, nameof(hasher));
        _precision = DefaultPrecision;
        _hasher = hasher;
        _registers = new byte[1 << _precision];
    }

    /// <summary>
    /// Creates an estimator with the given precision and a caller-supplied hash.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="precision"/> is outside 4 to 18.
    /// </exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="hasher"/> is null.</exception>
    public HyperLogLog(int precision, Func<TObs, ulong> hasher)
    {
        Require.NotNull(hasher, nameof(hasher));
        _precision = CheckedPrecision(precision);
        _hasher = hasher;
        _registers = new byte[1 << _precision];
    }


    private static int CheckedPrecision(int precision)
    {
        if (precision < MinPrecision || precision > MaxPrecision)
        {
            throw new ArgumentOutOfRangeException(
                nameof(precision), precision,
                $"Precision must be between {MinPrecision} and {MaxPrecision}. " +
                "Below that the estimate says almost nothing, and above it the " +
                "register array costs more than the accuracy is worth.");
        }
        return precision;
    }

    public override long Nobs => _nobs;

    /// <summary>
    /// Gets the address precision: the estimator has 2^precision registers.
    /// </summary>
    public int Precision => _precision;

    /// <summary>
    /// Gets the estimated number of distinct observations fitted, or 0 for an empty estimator.
    /// </summary>
    /// <remarks>
    /// The estimator is unbiased across the whole range, so a small count is usually exact or
    /// one or two off. For large counts the relative standard error is near
    /// 1.04 / sqrt(2^precision).
    /// </remarks>
    public double Estimate => EstimateImpl();

    /// <summary>
    /// Gets the theoretical standard error of the estimate, 1.04 / sqrt(2^precision),
    /// relative to the distinct count.
    /// </summary>
    public double StandardError => 1.04 / Math.Sqrt((double)(1 << _precision));


    public override void Fit(TObs value)
    {
        UncheckedFit(value, 1);
    }

    public override void UncheckedFit(TObs value)
    {
        UncheckedFit(value, 1);
    }

    public override void Fit(TObs value, long count)
    {
        Require.NonNegative(count);
        if (count == 0) return;
        UncheckedFit(value, count);
    }

    /// <summary>
    /// Repeating an observation cannot change the register state, but the count still moves
    /// the observation total.
    /// </summary>
    public override void UncheckedFit(TObs value, long count)
    {
        checked { _nobs += count; }
        if (count == 0) return;
        Observe(value);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        _nobs = 0;
        for (var i = 0; i < _registers.Length; i++) _registers[i] = 0;
    }

    public override HyperLogLog<TObs> CloneEmpty() => new(_precision, _hasher);

    /// <summary>
    /// Takes the larger value of each register from both sketches. Both must share a
    /// precision.
    /// </summary>
    public override void Merge(HyperLogLog<TObs> other)
    {
        // Registers only correspond when the precisions agree: two different arrays hash
        // their streams apart, so the max of two arrays of different shapes is meaningless.
        if (_precision != other.Precision)
        {
            throw new ArgumentException(
                "Estimators must have the same precision to be merged: their registers " +
                $"do not correspond. This one has precision {_precision} and the other {other.Precision}.",
                nameof(other));
        }

        for (var i = 0; i < _registers.Length; i++)
        {
            if (other._registers[i] > _registers[i]) _registers[i] = other._registers[i];
        }

        checked { _nobs += other.Nobs; }
    }

    public override string ToString() => base.ToString() + $" | n̂={Estimate:G5}";


    /// <summary>
    /// Hashes one observation and folds it into the sketch.
    /// </summary>
    private void Observe(TObs value)
    {
        var hash = _hasher(value);

        // The top precision bits pick the register; the bits under them contribute the
        // rank. The register stores the longest run of leading zeros in those bits plus
        // one, so a first bit of one is rank 1 and an all-zero remainder is rank
        // 64 - precision + 1, the largest rank a byte can ever need here.
        var index = (int)(hash >> (64 - _precision));
        var rank = 1;
        for (var bit = 1UL << (63 - _precision); bit != 0UL && (hash & bit) == 0UL; bit >>= 1)
        {
            rank++;
        }

        if (rank > _registers[index]) _registers[index] = (byte)rank;
    }

    /// <summary>
    /// The default hash: the built-in hash of the value pushed through a strong bit mixer.
    /// </summary>
    private static ulong DefaultHash(TObs value)
    {
        // The sign-extended built-in hash leaves the upper half of the word as 0s or 1s;
        // the multiplicative rounds below spread those bits across the whole word, so
        // the sign extension costs nothing.
        var z = (ulong)value.GetHashCode();
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>
    /// Computes the estimate from the current registers.
    /// </summary>
    private double EstimateImpl()
    {
        var q = 64 - _precision;

        // How many registers hold each value. Index 0 is the registers never set, and
        // index q + 1 the ones that saw the longest run of zeros this sketch can record.
        var counts = new int[q + 2];
        foreach (var register in _registers)
        {
            counts[register]++;
        }

        var m = (double)(1 << _precision);

        // Start the denominator at the saturated end: registers that are not saturated
        // contribute through tau, and the fold over k below spends the register values
        // as descending powers of two, the harmonic mean the paper derives.
        var z = m * Tau((m - counts[q + 1]) / m);
        for (var k = q; k >= 1; k--)
        {
            z = 0.5 * (z + counts[k]);
        }

        // Zero registers enter through sigma in place of linear counting.
        z += m * Sigma(counts[0] / m);

        return AlphaInfinity * m * m / z;
    }

    /// <summary>
    /// Corrects the estimate for registers that are still zero.
    /// </summary>
    private static double Sigma(double x)
    {
        if (x == 1.0)
        {
            // Every register still zero: the estimate is zero, reached through an
            // infinite denominator rather than a special case.
            return double.PositiveInfinity;
        }

        var y = 1.0;
        var z = x;
        double previous;
        do
        {
            x *= x;
            previous = z;
            z += x * y;
            y += y;
        }
        while (previous != z);

        return z;
    }

    /// <summary>
    /// Corrects the estimate for saturated registers.
    /// </summary>
    private static double Tau(double x)
    {
        if (x == 0.0 || x == 1.0)
        {
            // No saturation at all (or all of it): the term vanishes exactly.
            return 0.0;
        }

        var y = 1.0;
        var z = 1.0 - x;
        double previous;
        do
        {
            x = Math.Sqrt(x);
            previous = z;
            y *= 0.5;
            z -= (1.0 - x) * (1.0 - x) * y;
        }
        while (previous != z);

        return z / 3.0;
    }
}
