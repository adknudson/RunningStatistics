using System;

namespace RunningStatistics;

/// <summary>
/// Estimates a cumulative distribution from the observations, using a fixed number of bins.
/// </summary>
/// <remarks>
/// The bins are filled by fixed-size windows of observations. Until the first window is full
/// the readouts are undefined and report <see cref="double.NaN"/>.
/// </remarks>
public sealed class EmpiricalCdf : RunningStatisticBase<double, EmpiricalCdf>
{
    private readonly double[] _buffer;
    private readonly double[] _values;
    private readonly Extrema _extrema;

    // Where the next observation goes in the circular buffer. This is the observation
    // count modulo the bin count, kept as a field so a single fit does not pay a
    // virtual count read and a 64-bit division to find its slot. Every member that
    // moves observations through the buffer advances this cursor in step.
    private int _windowPos;
    
    /// <summary>
    /// Creates an empirical CDF with the given number of bins.
    /// </summary>
    /// <param name="numBins">The number of bins to use. Must be >= 2.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="numBins"/> is less than 2.</exception>
    public EmpiricalCdf(int numBins = 200)
    {
        if (numBins < 2)
        {
            throw new ArgumentOutOfRangeException(
                nameof(numBins), numBins, "The number of bins must be >=2.");
        }
        
        NumBins = numBins;
        _buffer = new double[NumBins];
        _values = new double[NumBins + 2];
        _extrema = new Extrema();
    }


    /// <summary>
    /// Gets the values excluding the minimum and maximum, which the carried
    /// <see cref="Extrema"/> handles.
    /// </summary>
    private Span<double> Values => _values.AsSpan(1, NumBins);

    public override long Nobs => _extrema.Nobs;
    
    /// <summary>
    /// Gets the number of bins.
    /// </summary>
    public int NumBins { get; }
    
    /// <summary>
    /// Gets the median of the empirical CDF. NaN while the observation count is below the
    /// bin count.
    /// </summary>
    public double Median => Quantile(0.5);
    
    /// <summary>
    /// Gets the minimum value observed.
    /// </summary>
    public double Min => _extrema.Min;
    
    /// <summary>
    /// Gets the maximum value observed.
    /// </summary>
    public double Max => _extrema.Max;


    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is NaN or infinity.
    /// </exception>
    public override void Fit(double value)
    {
        Require.Finite(value);
        UncheckedFit(value, 1);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(double value)
    {
        UncheckedFit(value, 1);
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
        UncheckedFit(value, count);
    }

    /// <inheritdoc/>
    public override void UncheckedFit(double value, long count)
    {
        var numBins = NumBins;
        var windowPos = _windowPos;
        var valuesView = Values;
        
        // Prefix: fill the rest of the current circular-buffer window with the value.
        var prefix = Math.Min(count, (long)numBins - windowPos);
        var prefixEnd = windowPos + (int)prefix;
        for (var s = windowPos; s < prefixEnd; s++)
        {
            _buffer[s] = value;
        }
        
        _extrema.UncheckedFit(value, prefix);
        count -= prefix;
        
        if (prefixEnd == numBins)
        {
            // The prefix completed a window, so replay blends now. Completing the window
            // has advanced Nobs to a positive multiple of numBins, so the blend weight
            // numBins / Nobs lies in (0, 1] and needs no per-blend probability check.
            if (windowPos != 0)
            {
                // The window mixes slots this call did not write, so replay sorts them.
                Array.Sort(_buffer);
                for (var k = 0; k < numBins; k++)
                {
                    valuesView[k] = Utils.Smooth(valuesView[k], _buffer[k], (double)numBins / Nobs);
                }
            }
            else
            {
                // The window is all this value, so replay's sort is an observed no-op
                // and every sorted slot equals value.
                for (var k = 0; k < numBins; k++)
                {
                    valuesView[k] = Utils.Smooth(valuesView[k], value, (double)numBins / Nobs);
                }
            }
        }
        
        // Full windows: every whole window is this value repeated, so replay's sort is a
        // no-op and the blend uses the value directly. The blends stay one per flush, in
        // replay order; that sequential chain is what keeps the result bitwise exact. The
        // extrema fold all whole windows at once, a form proven bitwise equal to the
        // single-fit loop by the Extrema gate (Gate_ExtremaWeightedFitBitwiseEqualsLoop).
        var windows = count / numBins;
        if (windows > 0)
        {
            var flushed = Nobs;
            _extrema.UncheckedFit(value, windows * numBins);
            for (var j = 1L; j <= windows; j++)
            {
                // The weight's denominator is flushed plus at least one window of
                // observations, never below numBins, so alpha stays in (0, 1].
                var alpha = (double)numBins / (flushed + j * numBins);
                for (var s = 0; s < numBins; s++)
                {
                    _buffer[s] = value;
                }
                
                for (var k = 0; k < numBins; k++)
                {
                    valuesView[k] = Utils.Smooth(valuesView[k], value, alpha);
                }
            }
            
            count -= windows * numBins;
        }
        
        // Tail: a partial window, stored for a later flush. No blend fires here.
        for (var s = 0; s < (int)count; s++)
        {
            _buffer[s] = value;
        }

        _extrema.UncheckedFit(value, count);

        // The window left count slots filled when the last window closed on the
        // prefix boundary; otherwise the window stopped at prefixEnd.
        _windowPos = prefixEnd == numBins ? (int)count : prefixEnd;
    }

    public override void Reset()
    {
        for (var i = 0; i < NumBins; i++)
        {
            Values[i] = 0;
            _buffer[i] = 0;
        }

        _extrema.Reset();
        _windowPos = 0;
    }
    
    public override EmpiricalCdf CloneEmpty() => new(NumBins);

    /// <summary>
    /// Merges another empirical CDF into this one.
    /// </summary>
    /// <param name="empiricalCdf">The other empirical CDF to merge in. Its bin count must
    /// match this one's.</param>
    /// <remarks>
    /// The two objects must share a bin count. Otherwise the merge throws and leaves this
    /// object unchanged. Use <see cref="InexactMerge" /> to combine different sizes.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Thrown when the other empirical CDF has a different number of bins.
    /// This empirical CDF keeps its state when the merge throws.
    /// </exception>
    public override void Merge(EmpiricalCdf empiricalCdf)
    {
        // The shape check runs before any state is touched, so a rejected merge leaves
        // this object exactly as it was: an approximation of a mismatched pair belongs
        // to InexactMerge, not to a half-applied merge here.
        if (NumBins != empiricalCdf.NumBins)
        {
            throw new ArgumentException($"The two {nameof(EmpiricalCdf)} objects must have the same batch size. " +
                                        $"Got {NumBins} and {empiricalCdf.NumBins}.");
        }

        // Only observations fully flushed into each object's Values array may carry
        // weight in the blend. Slots of empiricalCdf beyond its flushed region
        // are stale, and they hold zeros until the first flush. This object
        // must instead replay observations still sitting in that buffer, rather
        // than represent them through those slots.
        // The buffer cursor gives the unflushed count. An earlier mismatched-bin
        // InexactMerge can leave the cursor different from Nobs % NumBins.
        var otherPartial = empiricalCdf._windowPos;
        var thisFlushed = Nobs - _windowPos;
        var otherFlushed = empiricalCdf.Nobs - otherPartial;

        var flushedTotal = thisFlushed + otherFlushed;
        if (flushedTotal > 0)
        {
            // alpha is a ratio of two non-negative flush counts, so it lies in [0, 1]
            // and the bins can blend without the per-blend probability check.
            var alpha = (double) otherFlushed / flushedTotal;
            for (var k = 0; k < NumBins; k++)
            {
                Values[k] = Utils.Smooth(Values[k], empiricalCdf.Values[k], alpha);
            }
        }

        // Counts, min and max for all of the source's observations, including its unflushed tail.
        _extrema.Merge(empiricalCdf._extrema);

        // Replay the source's still-unflushed buffer values through this object's own buffer
        // and quantile-value update. Their counts and extremes were already merged above, so
        // they must not be re-fitted to the extremes here. The replay starts from this
        // object's buffer cursor, and replayCount starts from the observations that precede
        // the replayed tail in the merged stream. Each replayed value raises replayCount, and
        // each flush uses that running count so its weight never includes tail values that
        // have not been replayed yet.
        var pos = _windowPos;
        var replayCount = Nobs - otherPartial;

        for (var r = 0; r < otherPartial; r++)
        {
            _buffer[pos] = empiricalCdf._buffer[r];
            pos++;
            replayCount++;

            if (pos < NumBins) continue;

            Array.Sort(_buffer);
            // The window holds NumBins observations and replayCount includes its last
            // value, so the weight NumBins / replayCount stays in (0, 1].
            for (var k = 0; k < NumBins; k++)
            {
                Values[k] = Utils.Smooth(Values[k], _buffer[k], (double)NumBins / replayCount);
            }

            pos = 0;
        }

        // The replay advanced the buffer cursor from this object's own slot, so the next
        // fit writes at pos.
        _windowPos = pos;
    }

    /// <summary>
    /// Merges another empirical CDF into this one, approximating the other's distribution
    /// on this one's bin grid when the bin counts differ.
    /// </summary>
    /// <param name="empiricalCdf">The other empirical CDF to merge in. It may have any
    /// number of bins.</param>
    /// <remarks>
    /// Same bin count: this method merges exactly like <see cref="Merge" />.
    ///
    /// Different bin counts: the other's quantile curve is sampled at this object's bin
    /// positions and blended in. The observation counts, the extremes and this object's own
    /// bins stay exact. The other's distribution is approximate.
    /// </remarks>
    public void InexactMerge(EmpiricalCdf empiricalCdf)
    {
        if (NumBins == empiricalCdf.NumBins)
        {
            Merge(empiricalCdf);
            return;
        }

        // Only observations a flush has already blended into the bin arrays may carry
        // weight in this blend. Each side's slots past its own flushed region are stale,
        // and they hold zeros until that side's first flush, so both flush counts must be
        // read before anything here mutates this object or its extrema. This object's
        // flushed region runs on its own bin count, the other's on the other's. Each
        // buffer cursor gives the unflushed count, because an earlier mismatched-bin
        // InexactMerge can leave the cursor different from Nobs % NumBins.
        var otherPartial = empiricalCdf._windowPos;
        var thisFlushed = Nobs - _windowPos;
        var otherFlushed = empiricalCdf.Nobs - otherPartial;

        // A side with no flushed observation contributes no curve at all, so a pair that
        // has never flushed blends nothing: its whole history is raw and the replay below
        // carries it. A non-negative flush count sum also means the blend weight below is
        // a ratio of counts, hence a probability in [0, 1] that needs no per-blend check.
        if (otherFlushed > 0)
        {
            var alpha = (double)otherFlushed / (thisFlushed + otherFlushed);

            // The other's curve is sampled at this object's bin positions. Quantile maps
            // a probability onto the window position (NumBins + 1) p, so this object's
            // bin k, zero-based, sits at probability (k + 1) / (NumBins + 1). Sampling
            // that way keeps the blended bins in the same order the window needs: both
            // curves are non-decreasing, and one weight across two sorted runs leaves a
            // sorted run.
            //
            // The other's Quantile only answers once its own count reaches its own bin
            // count, which is exactly when its flushed count is positive: the guard above
            // is that precondition, and the sampled probabilities are all proper ones.
            var valuesView = Values;
            for (var k = 0; k < NumBins; k++)
            {
                var otherEstimate = empiricalCdf.Quantile((k + 1.0) / (NumBins + 1));
                valuesView[k] = Utils.Smooth(valuesView[k], otherEstimate, alpha);
            }
        }

        // Counts, min and max for all of the source's observations, including its
        // unflushed tail. The extrema carry no bin structure, so this fold stays exact
        // whatever the two bin counts are.
        _extrema.Merge(empiricalCdf._extrema);

        // Replay the source's still-unflushed buffer values through this object's own
        // buffer and flush. Their counts and extremes were already merged above, so they
        // must not be fitted to the extrema a second time here. The replay starts at this
        // object's buffer cursor, not at a slot derived from Nobs: when the source's
        // flushed count is not a multiple of this object's bin count, those positions
        // differ and writing at the wrong slot would overwrite this object's partial
        // window. Each replayed value raises replayCount, and each flush uses that running
        // count so its weight never includes tail values that have not been replayed yet.
        var pos = _windowPos;
        var replayCount = Nobs - otherPartial;

        for (var r = 0; r < otherPartial; r++)
        {
            _buffer[pos] = empiricalCdf._buffer[r];
            pos++;
            replayCount++;

            if (pos < NumBins) continue;

            Array.Sort(_buffer);
            // A flush fires at a window's last slot, so replayCount is at least NumBins
            // and the weight NumBins / replayCount stays in (0, 1].
            for (var k = 0; k < NumBins; k++)
            {
                Values[k] = Utils.Smooth(Values[k], _buffer[k], (double)NumBins / replayCount);
            }

            pos = 0;
        }

        // The replay advanced the buffer cursor from this object's own slot. With
        // mismatched bin counts the resulting cursor need not equal Nobs % NumBins, so
        // store the actual position.
        _windowPos = pos;
    }

    /// <summary>
    /// Finds the pth quantile of the empirical CDF.
    /// </summary>
    /// <remarks>
    /// The estimate needs at least one full window of observations. Below the bin count it
    /// returns <see cref="double.NaN"/>. An invalid probability still throws.
    /// </remarks>
    /// <param name="p">The probability for which to find the quantile. It must lie between 0 and 1.</param>
    /// <returns>The pth quantile, or <see cref="double.NaN"/> when the number of observations
    /// is less than the number of bins.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="p"/> is not a valid probability.</exception>
    public double Quantile(double p)
    {
        Require.ValidProbability(p);

        if (Nobs < NumBins)
        {
            return double.NaN;
        }

        switch (p)
        {
            case 0:
                return Min;
            case 1:
                return Max;
        }

        // The interpolation window: the minimum, the bins in order, then the maximum.
        // p is a proven probability here, so i is non-negative and its fractional part
        // r is in [0, 1): the three blends below may skip the probability check.
        var i = (NumBins - 1 + 2) * p;
        var r = i % 1; // fractional part of i
        
        // A position below the first bin interpolates between the minimum and the first bin.
        if (i < 1)
        {
            return Utils.Smooth(Min, Values[0], r);
        }
        
        // A position past the last bin interpolates between the last bin and the maximum.
        if (i >= NumBins)
        {
            // ReSharper disable once UseIndexFromEndExpression
            return Utils.Smooth(Values[Values.Length - 1], Max, r);
        }
        
        // Otherwise the position falls between two neighboring bins. Interpolate between them.
        var fi = (int)Math.Floor(i) - 1;
        var ci = (int)Math.Ceiling(i) - 1;
        return Utils.Smooth(Values[fi], Values[ci], r);
    }

    /// <summary>
    /// Gets the probability that an observation is at or below a value.
    /// </summary>
    /// <remarks>
    /// The estimate needs at least one full window of observations. Below the bin count it
    /// returns <see cref="double.NaN"/>. A NaN query still throws.
    /// </remarks>
    /// <param name="x">The value for which to compute the CDF.</param>
    /// <returns>The probability that X will take on a value less than or equal to x, or
    /// <see cref="double.NaN"/> when the number of observations is less than the number of bins.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="x"/> is NaN.</exception>
    public double Cdf(double x)
    {
        Require.NotNaN(x);
        
        if (Nobs < NumBins)
        {
            return double.NaN;
        }
        
        if (x < Min)
        {
            return 0;
        }
        
        if (x >= Max)
        {
            return 1;
        }
        
        // set the min and max values. The rest are already set due to the Values span.
        _values[0] = Min;
        // ReSharper disable once UseIndexFromEndExpression
        _values[_values.Length - 1] = Max;
        
        // Upper-bound binary search for the index of the first value greater
        // than x. The window between the stamped slots never decreases: each
        // flush blends two sorted runs with one weight through the monotone
        // Smooth, so equal-weight blends keep it sorted, and Min and Max
        // bracket every window value. The stamped maximum at the tail sits
        // above x, so a greater slot always exists and the search ends at the
        // first one, the same index a full scan answers, duplicates included.
        var low = 0;
        var high = _values.Length - 1;
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (_values[mid] > x)
            {
                high = mid;
            }
            else
            {
                low = mid + 1;
            }
        }

        var i = low;
        
        // The query now lies between the window value just below it and the one above it.
        
        // How far the query sits through that span, as a fraction of the span's width.
        // The search left _values[i - 1] <= x < _values[i], so r is a non-negative gap
        // over a not-smaller one: a fraction in [0, 1], blendable unchecked.
        var r = (x - _values[i - 1]) / (_values[i] - _values[i - 1]);
        
        // Interpolate between the two window positions and scale by the window length.
        return Utils.Smooth(i - 1, i, r) / _values.Length;
    }

    public override string ToString() => base.ToString() 
        + $" | Min={Min:F2}, Q1={Quantile(0.25):F2}, Median={Median:F2}, Q3={Quantile(0.75):F2}, Max={Max:F2}";
}
