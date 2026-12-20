using System;
using System.Numerics;

namespace RunningStatistics;

/// <summary>
/// The Xoshiro256++ generator. It has 256 bits of state and a period of 2^256 - 1.
/// </summary>
/// <remarks>
/// The generator is not cryptographically secure. It is intended for sampling and simulation.
/// The state must not be all zero; seeding through <see cref="SplitMix"/> prevents that
/// because four consecutive SplitMix outputs cannot all be zero.
/// </remarks>
internal struct Xoshiro
{
    private ulong _s0;
    private ulong _s1;
    private ulong _s2;
    private ulong _s3;

    /// <summary>
    /// Creates a generator with the given state words.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when all four state words are zero.</exception>
    public Xoshiro(ulong s0, ulong s1, ulong s2, ulong s3)
    {
        if ((s0 | s1 | s2 | s3) == 0)
        {
            throw new ArgumentException("The state must not be all zero.");
        }

        _s0 = s0;
        _s1 = s1;
        _s2 = s2;
        _s3 = s3;
    }

    /// <summary>
    /// Advances the generator and returns the next 64-bit value.
    /// </summary>
    public ulong NextUInt64()
    {
        unchecked
        {
            var result = BitOperations.RotateLeft(_s0 + _s3, 23) + _s0;
            var t = _s1 << 17;

            _s2 ^= _s0;
            _s3 ^= _s1;
            _s1 ^= _s2;
            _s0 ^= _s3;

            _s2 ^= t;
            _s3 = BitOperations.RotateLeft(_s3, 45);

            return result;
        }
    }

    /// <summary>
    /// Returns a uniformly distributed value in the interval [0, <paramref name="bound"/>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="bound"/> is zero.
    /// </exception>
    public ulong NextUInt64(ulong bound)
    {
        if (bound == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bound), bound, "The bound must be greater than zero.");
        }

        unchecked
        {
            // Lemire's method multiplies the generator output by the bound and rejects the low
            // product values that would bias the upper half.
            var product = (UInt128)NextUInt64() * bound;
            var low = (ulong)product;
            if (low < bound)
            {
                var threshold = (0UL - bound) % bound;
                while (low < threshold)
                {
                    product = (UInt128)NextUInt64() * bound;
                    low = (ulong)product;
                }
            }

            return (ulong)(product >> 64);
        }
    }

    /// <summary>
    /// Returns a uniformly distributed double-precision value in the interval [0, 1). The
    /// value uses the upper 53 bits, which are all the significand can hold exactly.
    /// </summary>
    public double NextDouble()
    {
        return (NextUInt64() >> 11) * (1.0 / (1UL << 53));
    }
}
