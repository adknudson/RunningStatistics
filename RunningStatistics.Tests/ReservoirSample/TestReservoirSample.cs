using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace RunningStatistics.Tests.ReservoirSample;

/// <summary>
/// Correctness gates for ReservoirSample (issue #43). Every trial builds a
/// fresh reservoir, because the type has no seed and draws from Random.Shared.
/// The data streams are fixed runs of distinct integers: the randomness under
/// test here is the reservoir's own draws, and integer values make set
/// membership exact. The statistical bands are six
/// standard deviations of the binomial inclusion count plus four counts: an
/// observation sits in the sample with probability k/n (Algorithm R), so its
/// hit count over T trials is Binomial(T, k/n), and six sigma leaves several
/// times the spread an honest uniform sampler still needs. A red fact means
/// the draw step, the replace rule or the merge is wrong; fix that, and do
/// not widen a band to make a fact pass.
/// </summary>
public class TestReservoirSample
{
    private static List<double> RangeStream(long from, int n)
    {
        var xs = new List<double>(n);
        for (var i = 0; i < n; i++) xs.Add((double)(from + i));
        return xs;
    }

    private static ReservoirSample<double> Fresh(int sampleSize)
        => new RunningStatistics.ReservoirSample<double>(sampleSize);

    private static HashSet<double> AsSet(ReservoirSample<double> stat)
        => new(stat.Sample);

    /// <summary>
    /// The statistical band for a hit count: six standard deviations of the
    /// binomial draw plus four counts of slack.
    /// </summary>
    private static double Band(int trials, double p)
        => 6.0 * Math.Sqrt(trials * p * (1.0 - p)) + 4.0;

    [Fact]
    public void Gate_ReservoirSample_InclusionFrequencyMatchesKOverN()
    {
        // Independent streams, fresh seeded reservoirs: every observation of
        // every stream must sit in the sample with probability k / n. n=200,
        // k=20, 800 trials: expected 80 hits per observation, band from the
        // binomial spread at six sigma plus slack.
        const int k = 20;
        const int n = 200;
        const int trials = 800;
        var p = (double)k / n;
        var expected = trials * p;
        var band = Band(trials, p);

        var xs = RangeStream(0L, n);
        var hits = new int[n];
        for (var t = 0; t < trials; t++)
        {
            var stat = Fresh(k);
            for (var i = 0; i < n; i++) stat.Fit(xs[i]);
            Assert.Equal((long)n, stat.Nobs);
            Assert.Equal(k, stat.SampleCount);

            var seenSet = AsSet(stat);
            for (var i = 0; i < n; i++)
            {
                if (seenSet.Contains(xs[i])) hits[i]++;
            }
        }

        for (var i = 0; i < n; i++)
        {
            Assert.True(Math.Abs(hits[i] - expected) <= band,
                        $"observation {i} (n={n}, k={k}, {trials} trials): hits {hits[i]}, expected {expected:F1}, band ±{band:F1}");
        }
    }

    [Fact]
    public void Gate_ReservoirSample_KeepsWholeStreamBeforeReservoirFull()
    {
        // Julia's convention, mirrored: while the stream is shorter than k the
        // sample is the whole stream, in fit order, and at exactly k it still is.
        var k = 10;
        var shortStream = RangeStream(5L, 7);
        var stat = Fresh(k);
        stat.Fit(shortStream);
        Assert.True(stat.Sample.SequenceEqual(shortStream),
                    "stream shorter than k must sit whole in the sample, in fit order");
        Assert.Equal(7L, stat.Nobs);
        Assert.Equal(7, stat.SampleCount);

        var exactStream = RangeStream(0L, k);
        var exact = Fresh(k);
        exact.Fit(exactStream);
        Assert.True(exact.Sample.SequenceEqual(exactStream), "at exactly k the reservoir is the stream");
        Assert.Equal((long)k, exact.Nobs);
        Assert.Equal(k, exact.SampleCount);
    }

    [Fact]
    public void Gate_ReservoirSample_SampleSizeAndNobsInvariants()
    {
        // The reservoir never exceeds k slots, and Nobs counts every
        // observation, not just the ones that made it into the sample.
        foreach (var n in new[] { 0, 1, 9, 10, 11, 100, 500 })
        {
            var stat = Fresh(10);
            var xs = RangeStream(0L, n);
            for (var i = 0; i < n; i++) stat.Fit(xs[i]);
            Assert.Equal((long)n, stat.Nobs);
            Assert.Equal(Math.Min(n, 10), stat.SampleCount);
            Assert.True(stat.SampleCount <= 10, $"n={n}: sample size never exceeds k=10");
        }
    }

    [Fact]
    public void Gate_ReservoirSample_WeightedFitMaintainsInvariants()
    {
        // A weighted fit of count copies counts every copy and fills the
        // reservoir. k=8 and count=50 straddles the fill boundary, and the
        // sample holds only the fitted value.
        foreach (var value in new[] { 3.25, -7.5 })
        {
            const long count = 50;

            var weighted = Fresh(8);
            weighted.Fit(value, count);

            Assert.Equal(count, weighted.Nobs);
            Assert.Equal(8, weighted.SampleCount);
            Assert.All(weighted.Sample, item => Assert.Equal(value, item));
        }
    }

    [Fact]
    public void Gate_ReservoirSample_BatchRoutesProduceReservoirs()
    {
        // The batch routes fold into a fresh reservoir and merge it in. The
        // batch and its weighted pairs each keep the right counts and a
        // sample drawn from the fitted values.
        const int k = 10;
        const int n = 120;
        var xs = RangeStream(0L, n);

        var batch = Fresh(k);
        batch.Fit(xs);
        Assert.Equal((long)n, batch.Nobs);
        Assert.Equal(k, batch.SampleCount);
        Assert.True(batch.Sample.All(xs.Contains), "batch fit returned a value that was not fitted");

        var pairs = new List<KeyValuePair<double, long>>(n);
        foreach (var x in xs) pairs.Add(new(x, 2L));
        var paired = Fresh(k);
        paired.Fit(pairs);
        Assert.Equal(2L * n, paired.Nobs);
        Assert.Equal(k, paired.SampleCount);
        Assert.True(paired.Sample.All(xs.Contains), "the pairs route returned a value that was not fitted");
    }

    [Fact]
    public void Gate_ReservoirSample_MergeUniformOverUnion()
    {
        // Two disjoint streams, each reservoir uniform over its own stream:
        // merging must leave a sample uniform over the union, at k / (n1 + n2)
        // per observation. n1 = n2 = 60, k = 15, 800 trials: expected 100
        // hits, band at six sigma plus slack. Both reservoirs are full here,
        // so the slot-wise merge of OnlineStats.jl runs and the marginal is
        // exact in expectation.
        const int k = 15;
        const int n = 60;
        const int trials = 800;
        var p = (double)k / (2 * n);
        var expected = trials * p;
        var band = Band(trials, p);

        var xs1 = RangeStream(0L, n);
        var xs2 = RangeStream(1000L, n);
        var hits = new int[2 * n];
        for (var t = 0; t < trials; t++)
        {
            var a = Fresh(k);
            var b = Fresh(k);
            for (var i = 0; i < n; i++) a.Fit(xs1[i]);
            for (var i = 0; i < n; i++) b.Fit(xs2[i]);
            a.Merge(b);
            Assert.Equal(2L * n, a.Nobs);
            Assert.Equal(k, a.SampleCount);

            var seenSet = AsSet(a);
            for (var i = 0; i < n; i++)
            {
                if (seenSet.Contains(xs1[i])) hits[i]++;
                if (seenSet.Contains(xs2[i])) hits[n + i]++;
            }
        }

        for (var i = 0; i < 2 * n; i++)
        {
            Assert.True(Math.Abs(hits[i] - expected) <= band,
                        $"merged union (k={k}, n1=n2={n}, {trials} trials): hits {hits[i]}, expected {expected:F1}, band ±{band:F1}");
        }
    }

    [Fact]
    public void Gate_ReservoirSample_MergeMixedFullAndPartialUniform()
    {
        // A partial reservoir holds its whole stream, so merging it with a
        // full reservoir must leave every observation in the union with
        // inclusion probability min(n1 + n2, k) / (n1 + n2), in both merge
        // directions. k=10, partial n=1, full n=100, 800 trials.
        const int k = 10;
        const int nPartial = 1;
        const int nFull = 100;
        const int trials = 800;
        const int total = nPartial + nFull;
        var p = (double)k / total;
        var expected = trials * p;
        var band = Band(trials, p);

        var xsPartial = RangeStream(0L, nPartial);
        var xsFull = RangeStream(1000L, nFull);
        var hitsPartialFirst = new int[total];
        var hitsFullFirst = new int[total];
        for (var t = 0; t < trials; t++)
        {
            var partial = Fresh(k);
            var full = Fresh(k);
            for (var i = 0; i < nPartial; i++) partial.Fit(xsPartial[i]);
            for (var i = 0; i < nFull; i++) full.Fit(xsFull[i]);
            partial.Merge(full);
            Assert.Equal((long)total, partial.Nobs);
            Assert.Equal(k, partial.SampleCount);
            var seenPartialFirst = AsSet(partial);
            for (var i = 0; i < nPartial; i++)
            {
                if (seenPartialFirst.Contains(xsPartial[i])) hitsPartialFirst[i]++;
            }
            for (var i = 0; i < nFull; i++)
            {
                if (seenPartialFirst.Contains(xsFull[i])) hitsPartialFirst[nPartial + i]++;
            }

            var partial2 = Fresh(k);
            var full2 = Fresh(k);
            for (var i = 0; i < nPartial; i++) partial2.Fit(xsPartial[i]);
            for (var i = 0; i < nFull; i++) full2.Fit(xsFull[i]);
            full2.Merge(partial2);
            Assert.Equal((long)total, full2.Nobs);
            Assert.Equal(k, full2.SampleCount);
            var seenFullFirst = AsSet(full2);
            for (var i = 0; i < nPartial; i++)
            {
                if (seenFullFirst.Contains(xsPartial[i])) hitsFullFirst[i]++;
            }
            for (var i = 0; i < nFull; i++)
            {
                if (seenFullFirst.Contains(xsFull[i])) hitsFullFirst[nPartial + i]++;
            }
        }

        for (var i = 0; i < total; i++)
        {
            Assert.True(Math.Abs(hitsPartialFirst[i] - expected) <= band &&
                        Math.Abs(hitsFullFirst[i] - expected) <= band,
                        $"mixed merge (k={k}, nPartial={nPartial}, nFull={nFull}, {trials} trials): hits {hitsPartialFirst[i]} / {hitsFullFirst[i]}, expected {expected:F1}, band ±{band:F1}");
        }
    }

    [Fact]
    public void Gate_ReservoirSample_MergeOrderTolerant()
    {
        // Both merge directions draw the same marginals: a into b and b into
        // a put every observation of the union in with probability k / (n1 + n2)
        // within the same band. The bits of the two merged samples differ, so
        // this gate asserts tolerance in distribution, not bitwise equality.
        const int k = 15;
        const int n = 60;
        const int trials = 400;
        var p = (double)k / (2 * n);
        var expected = trials * p;
        var band = Band(trials, p);

        var xs1 = RangeStream(0L, n);
        var xs2 = RangeStream(1000L, n);
        var hitsForward = new int[2 * n];
        var hitsBackward = new int[2 * n];
        for (var t = 0; t < trials; t++)
        {
            var a = Fresh(k);
            var b = Fresh(k);
            for (var i = 0; i < n; i++) a.Fit(xs1[i]);
            for (var i = 0; i < n; i++) b.Fit(xs2[i]);
            a.Merge(b);
            var inForward = AsSet(a);

            var a2 = Fresh(k);
            var b2 = Fresh(k);
            for (var i = 0; i < n; i++) a2.Fit(xs1[i]);
            for (var i = 0; i < n; i++) b2.Fit(xs2[i]);
            b2.Merge(a2);
            var inBackward = AsSet(b2);

            for (var i = 0; i < n; i++)
            {
                if (inForward.Contains(xs1[i])) hitsForward[i]++;
                if (inForward.Contains(xs2[i])) hitsForward[n + i]++;
                if (inBackward.Contains(xs1[i])) hitsBackward[i]++;
                if (inBackward.Contains(xs2[i])) hitsBackward[n + i]++;
            }
        }

        for (var i = 0; i < 2 * n; i++)
        {
            Assert.True(Math.Abs(hitsForward[i] - expected) <= band &&
                        Math.Abs(hitsBackward[i] - expected) <= band,
                        $"merge both directions (k={k}, n1=n2={n}, {trials} trials): hits {hitsForward[i]} / {hitsBackward[i]}, expected {expected:F1}, band ±{band:F1}");
        }
    }

    [Fact]
    public void Gate_ReservoirSample_CloneEquivalence()
    {
        // A clone holds the same sample, the same count and the same
        // capacity. It stores no generator state of its own because both
        // source and clone draw from Random.Shared.
        var stat = Fresh(12);
        stat.Fit(RangeStream(0L, 200));
        var clone = stat.Clone();

        Assert.True(stat.Sample.SequenceEqual(clone.Sample), "clone must hold the source's sample");
        Assert.Equal(stat.Nobs, clone.Nobs);
        Assert.Equal(stat.SampleSize, clone.SampleSize);

        var empty = stat.CloneEmpty();
        Assert.Equal(0L, empty.Nobs);
        Assert.Equal(0, empty.SampleCount);
        Assert.Equal(stat.SampleSize, empty.SampleSize);
    }

    [Fact]
    public void Gate_ReservoirSample_ResetAndDegeneratePaths()
    {
        // Reset clears the sample and count. The generator is not reset, so
        // refitting does not promise the same sample.
        var stat = Fresh(6);
        stat.Fit(RangeStream(0L, 40));
        stat.Reset();
        Assert.Equal(0L, stat.Nobs);
        Assert.Equal(0, stat.SampleCount);
        stat.Fit(RangeStream(100L, 5));
        Assert.Equal(5L, stat.Nobs);
        Assert.Equal(5, stat.SampleCount);

        // A count of zero changes nothing and spends no draws.
        stat.Fit(7.0, 0L);
        Assert.Equal(5L, stat.Nobs);
        Assert.Equal(5, stat.SampleCount);

        // A negative count throws before the reservoir moves.
        Assert.Throws<ArgumentOutOfRangeException>(() => stat.Fit(7.0, -1L));
        Assert.Equal(5L, stat.Nobs);

        // Merging an empty reservoir changes nothing.
        var full = Fresh(6);
        full.Fit(RangeStream(0L, 30));
        full.Merge(Fresh(6));
        Assert.Equal(30L, full.Nobs);
        Assert.Equal(6, full.SampleCount);

        // The empty receiver takes the other's sample and count: the merge of
        // nothing and something is something, copied in order.
        var emptyOne = Fresh(6);
        emptyOne.Merge(full);
        Assert.Equal(30L, emptyOne.Nobs);
        Assert.True(emptyOne.Sample.SequenceEqual(full.Sample), "empty receiver copies the other's reservoir in order");
    }

    [Fact]
    public void Gate_ReservoirSample_ConstructorValidation()
    {
        // k below one or past the ceiling throws: a reservoir of zero samples
        // nothing, and a million-item reservoir is already a whole collection.
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.ReservoirSample<double>(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.ReservoirSample<double>(-5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunningStatistics.ReservoirSample<double>((1 << 20) + 1));

        // The boundaries themselves must construct and hold.
        var big = new RunningStatistics.ReservoirSample<double>(1 << 20);
        Assert.Equal(1 << 20, big.SampleSize);
        var one = new RunningStatistics.ReservoirSample<double>(1);
        one.Fit(RangeStream(0L, 5));
        Assert.Equal(5L, one.Nobs);
        Assert.Equal(1, one.SampleCount);

        // A merge of different sample sizes throws and leaves both sides
        // alone: slots only correspond between reservoirs of one shape.
        var fours = Fresh(4);
        fours.Fit(RangeStream(0L, 9));
        var fives = Fresh(5);
        fives.Fit(RangeStream(0L, 9));
        Assert.Throws<ArgumentException>(() => fours.Merge(fives));
        Assert.Throws<ArgumentException>(() => fives.Merge(fours));
        Assert.Equal(9L, fours.Nobs);
        Assert.Equal(9L, fives.Nobs);
    }
}
