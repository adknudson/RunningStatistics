using System;
using System.Collections.Generic;

namespace RunningStatistics;

/// <summary>
/// <para>
/// Estimates the number of distinct observations fitted. The sketch holds a register
/// array of 2^p bytes, and that state never grows, however long the stream is. The
/// estimate's standard error is near 1.04 / sqrt(2^p), relative to the distinct count.
/// </para>
/// <para>
/// The sketch layout is Flajolet, Fusy, Gandouet and Meunier's 2007 HyperLogLog. A
/// hash maps every observation to a 64-bit value. The top p bits pick a register.
/// The register keeps the longest run of leading zeros seen in the bits under those p.
/// </para>
/// <para>
/// The readout uses Otmar Ertl's estimator ("New cardinality estimation algorithms
/// for HyperLogLog sketches", 2017, https://arxiv.org/abs/1702.01284). Two
/// corrections, sigma for empty registers and tau for saturated ones, take the role
/// of the 2007 paper's empirical small-range and large-range cases. One formula is
/// therefore unbiased across the whole cardinality range, and it needs no lookup
/// tables.
/// </para>
/// </summary>
/// <remarks>
/// The state is the register array alone. It costs 2^p bytes for every stream. The
/// default hash of a <see cref="TObs"/> is its built-in hash pushed through a strong
/// 64-bit bit mixer. The built-in hash of a number is often close to identity.
/// Consecutive integers would otherwise land in registers that the estimator reads
/// as one stream. Hand a constructor your own hash when your type has a better one.
/// The built-in hash is 32 bits wide, so it caps the count near 2^32 distinct. Pass
/// a 64-bit hash function to count past that.
/// </remarks>
public sealed class HyperLogLog<TObs> : RunningStatisticBase<TObs, HyperLogLog<TObs>>
    where TObs : notnull
{
    private readonly byte[] _registers;
    private readonly int _precision;
    private long _nobs;
    private readonly Func<TObs, ulong> _hasher;

    /// <summary>
    /// The smallest precision worth having: 16 registers put the standard error above
    /// a quarter, and below that the estimate says almost nothing.
    /// </summary>
    private const int MinPrecision = 4;

    /// <summary>
    /// The largest register array this builds: 2^18 bytes, a quarter of a megabyte.
    /// Its standard error is about 0.2%, and more memory than that buys accuracy
    /// nobody needs.
    /// </summary>
    private const int MaxPrecision = 18;

    /// <summary>
    /// The precision of the default constructor: 2^14 registers, 16 KB of state,
    /// about 0.81% standard error. Recent libraries pick this default as well.
    /// </summary>
    private const int DefaultPrecision = 14;

    /// <summary>
    /// 1 / (2 ln 2), the limit of the 2007 paper's alpha_m as the register count
    /// grows. Ertl's estimator uses this value at every precision. The per-size
    /// alpha special cases go away: its sigma and tau corrections absorb them.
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
    /// The address precision: the estimator has 2^precision registers.
    /// </summary>
    public int Precision => _precision;

    /// <summary>
    /// The estimated number of distinct observations fitted, 0 for an empty estimator.
    /// </summary>
    /// <remarks>
    /// For large distinct counts the standard error is near 1.04 / sqrt(2^precision).
    /// The estimator is unbiased across the whole cardinality range, so a small count
    /// is usually exact, or one or two apart, rather than wrong by a fraction of itself.
    /// </remarks>
    public double Estimate => EstimateImpl();

    /// <summary>
    /// The theoretical standard error of the estimate, 1.04 / sqrt(2^precision),
    /// relative to the distinct count. About 95% of estimates miss the distinct
    /// count by at most two times this value.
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
    /// Repeating an observation cannot change the register state. The update is a max,
    /// and the repeat hashes to the same register. The count moves the observation
    /// total, which other statistics read back and this one ignores.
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
    /// The default 64-bit hash: the built-in hash of the value pushed through a strong
    /// bit mixer, the last three steps of splitmix64. Without the mixer, types whose
    /// built-in hash is close to identity, all the integer types among them, feed the
    /// sketch values whose low bits change and whose high bits do not. The zero-run
    /// statistics then read such a stream as far fewer distinct items than it holds.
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
    /// Ertl's estimator over the current register array. The raw harmonic mean of the
    /// registers is biased at both ends of the cardinality range. Ertl adds two
    /// correction terms read from the register histogram itself, in place of the two
    /// empirical thresholds of the original paper. That is what makes the estimate
    /// unbiased at every cardinality, with no lookup tables.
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
    /// The correction for registers that are still zero. It takes a fraction of
    /// registers never set, and the term it adds replaces the linear-counting case
    /// of the 2007 paper.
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
    /// The correction for saturated registers. It takes the fraction of registers
    /// that are not saturated, and the term it adds replaces the large-range case
    /// of the 2007 paper.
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
