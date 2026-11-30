using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// Represents a running statistic that estimates the number of distinct observations fitted,
/// using a HyperLogLog sketch: a register array of 2^p bytes that never grows, whatever the
/// stream holds. The estimate's standard error is near 1.04 / sqrt(2^p) relative to the
/// distinct count.
///
/// The sketch layout is Flajolet, Fusy, Gandouet and Meunier's 2007 HyperLogLog: every
/// observation hashes to a 64-bit value, the top p bits pick a register, and the register
/// keeps the longest run of zeros seen in the bits after those p. The readout uses Otmar
/// Ertl's estimator ("New cardinality estimation algorithms for HyperLogLog sketches",
/// 2017, https://arxiv.org/abs/1702.01284), whose zero-register and saturated-register
/// corrections replace the 2007 paper's empirical small-range and large-range cases, so one
/// formula is unbiased across the whole cardinality range, with no lookup tables.
/// </summary>
/// <remarks>
/// The state is the register array alone: it costs 2^p bytes whatever the stream holds.
/// The default hash of a <see cref="TObs"/> is its built-in hash pushed through a strong
/// 64-bit bit mixer, because the built-in hash of a number is often close to identity —
/// consecutive integers would otherwise land in registers that the estimator reads as one
/// stream. A caller with a better hash for their type can hand it to a constructor.
/// Estimates for cardinalities beyond 2^32 are limited by that built-in 32-bit hash; pass
/// a 64-bit hash function if you need to count past that.
/// </remarks>
public sealed class HyperLogLog<TObs> : RunningStatisticBase<TObs, HyperLogLog<TObs>>
    where TObs : notnull
{
    private byte[] _registers;
    private int _precision;
    private long _nobs;
    private readonly Func<TObs, ulong> _hasher = null;

    /// <summary>
    /// The smallest register count worth having: 16 registers put the standard error above
    /// a quarter, so the estimate says almost nothing below this.
    /// </summary>
    private const int MinPrecision = 4;

    /// <summary>
    /// The largest register array this builds: 2^18 bytes is a quarter of a megabyte, and
    /// its standard error, about 0.2%, is smaller than a byte array is worth paying for.
    /// </summary>
    private const int MaxPrecision = 18;

    /// <summary>
    /// The precision of the default constructor: 2^14 registers, 16 KB of state, about
    /// 0.81% standard error. The common default across recent libraries.
    /// </summary>
    private const int DefaultPrecision = 14;

    /// <summary>
    /// 1 / (2 ln 2), the limit of the original alpha_m as the register count grows.
    /// Ertl's estimator uses this at every precision; the per-size alpha special cases of
    /// the 2007 paper are absorbed by its sigma and tau corrections instead.
    /// </summary>
    private const double AlphaInfinity = 0.5 / 0.69314718055994531;


    /// <summary>
    /// Creates an estimator with the default precision.
    /// </summary>
    public HyperLogLog()
    {
        _precision = DefaultPrecision;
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
    /// The address precision: the estimator has 2^precision registers.
    /// </summary>
    public int Precision => _precision;

    /// <summary>
    /// The estimated number of distinct observations fitted, 0 for an empty estimator.
    /// </summary>
    /// <remarks>
    /// The estimate's standard error is near 1.04 / sqrt(2^precision) for large distinct
    /// counts; the estimator is unbiased across the whole cardinality range, so small
    /// counts are usually exact or one or two apart rather than proportionally wrong.
    /// <para>
    /// Reading walks all 2^precision registers plus the two correction series: about
    /// 16 µs at p=12, about 63 µs at p=14 on a typical machine. Fitting stays around
    /// 35 ns per observation whatever p is, so the readout suits occasional reads — the
    /// end of a stream, or a monitoring interval — rather than a read after every
    /// observation. Cache a read value yourself if you need one per fit.
    /// </para>
    /// </remarks>
    public double Estimate => _Estimate();

    /// <summary>
    /// The theoretical standard error of the estimate, 1.04 / sqrt(2^precision),
    /// relative to the distinct count. A multiple of this bounds the error: about
    /// 95% of estimates miss by at most two of these.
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
    /// A repeat of an observation cannot change the register state: the update is a max,
    /// and the same value hashes to the same register. The count only moves the observation
    /// total, which the readouts of the other statistics need and this one does not.
    /// </summary>
    public override void UncheckedFit(TObs value, long count)
    {
        checked { _nobs += count; }
        if (count == 0) return;
        _Observe(value);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        _nobs = 0;
        for (var i = 0; i < _registers.Length; i++) _registers[i] = 0;
    }

    public override HyperLogLog<TObs> CloneEmpty() =>
        _hasher is null ? new(_precision) : new(_precision, _hasher);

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
    private void _Observe(TObs value)
    {
        var hash = _hasher is null ? _DefaultHash(value) : _hasher(value);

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
    /// The default 64-bit hash: the built-in hash of the value pushed through a strong
    /// bit mixer. The mixer is the last three steps of splitmix64. Without it, a type
    /// whose built-in hash is close to identity — every integer type — feeds HyperLogLog
    /// values whose low bits change and high bits do not, and the zero-run statistics
    /// read such a stream as far fewer distinct items than it holds.
    /// </summary>
    private static ulong _DefaultHash(TObs value)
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
    /// Ertl's estimator over the current register array. The raw harmonic mean of the
    /// registers is biased at both ends of the cardinality range; Ertl replaces the two
    /// empirical thresholds of the original paper with two correction terms read from the
    /// register histogram itself, which is what makes the estimate unbiased at every
    /// cardinality without any lookup tables.
    /// </summary>
    private double _Estimate()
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
    /// The correction for registers that are still zero: the fraction of registers never
    /// set, and the term it adds replaces the 2007 paper's linear-counting case.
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
    /// The correction for saturated registers: the fraction of registers that are NOT
    /// saturated, and the term it adds replaces the 2007 paper's large-range case.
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
