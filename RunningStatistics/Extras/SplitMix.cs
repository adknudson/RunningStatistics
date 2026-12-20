using System;

namespace RunningStatistics;

/// <summary>
/// The SplitMix64 generator. Its state is a single 64-bit word, and it advances by a fixed
/// odd increment before scrambling the result.
/// </summary>
/// <remarks>
/// Four consecutive outputs make a suitable seed for Xoshiro256PlusPlus. The output function
/// is a bijection and the state increment is odd, so four consecutive outputs are distinct
/// and cannot all be zero.
/// </remarks>
internal struct SplitMix
{
    private const ulong Increment = 0x9E3779B97F4A7C15UL;
    private const ulong Mix1 = 0xBF58476D1CE4E5B9UL;
    private const ulong Mix2 = 0x94D049BB133111EBUL;

    private ulong _state;

    /// <summary>
    /// Creates a generator with the given state. Any seed is valid.
    /// </summary>
    public SplitMix(ulong seed)
    {
        _state = seed;
    }

    /// <summary>
    /// Advances the generator and returns the next 64-bit value.
    /// </summary>
    public ulong NextUInt64()
    {
        unchecked
        {
            var z = _state += Increment;
            z = (z ^ (z >> 30)) * Mix1;
            z = (z ^ (z >> 27)) * Mix2;
            return z ^ (z >> 31);
        }
    }
}
