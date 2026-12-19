using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace RunningStatistics.Tests.BoundedHistogram;

public partial class TestBoundedHistogram
{
    // Correctness gates for BoundedHistogram (issue #47). Every stream is
    // seeded through PropertyHelpers, so a red fact reproduces exactly.
    // The exact identities — bin cap, bin count, mass conservation,
    // bitwise match against the naive closest-pair replay, bitwise
    // commutative and associative exact merges — are asserted as
    // equalities. The approximate readouts (Cdf, Quantile, Mean) carry
    // the straddling-mass band: twice the largest bin count plus two
    // counts, over the observation count, the allowance for the bins
    // whose mass can sit on either side of the readout's value. A red
    // fact means the merge rule, the leftmost tie-break or the merge
    // policy drifted; fix that, and do not widen a band.

    private static List<double> CentersOf(RunningStatistics.BoundedHistogram h)
    {
        var cs = new List<double>();
        foreach (var bin in h.Bins)
        {
            cs.Add(bin.Center);
        }

        return cs;
    }

    private static List<long> CountsOf(RunningStatistics.BoundedHistogram h)
    {
        var ns = new List<long>();
        foreach (var bin in h.Bins)
        {
            ns.Add(bin.Nobs);
        }

        return ns;
    }

    private static long CountSum(RunningStatistics.BoundedHistogram h)
    {
        var total = 0L;
        foreach (var bin in h.Bins)
        {
            total += bin.Nobs;
        }

        return total;
    }

    private static long MaxBinCount(RunningStatistics.BoundedHistogram h)
    {
        var max = 0L;
        foreach (var bin in h.Bins)
        {
            if (bin.Nobs > max) max = bin.Nobs;
        }

        return max;
    }

    // The band for the bin-reading approximations: twice the largest bin
    // count plus two counts, as a fraction of the stream.
    private static double CdfBand(RunningStatistics.BoundedHistogram h)
    {
        return (2.0 * MaxBinCount(h) + 2.0) / h.Nobs;
    }

    // A naive replay of the same rule, deliberately written the slow way:
    // append, insertion-sort from scratch, fold duplicate centers, then
    // merge the strictly-leftmost smallest gap. The production class and
    // this replay run the same arithmetic in the same decision order, so
    // their states must match bitwise, centers included.
    private static void ReferenceFit(List<double> cs, List<long> ns, int cap, double value, long count)
    {
        cs.Add(value);
        ns.Add(count);

        for (var i = cs.Count - 1; i > 0; i--)
        {
            if (!(cs[i - 1] <= cs[i]))
            {
                (cs[i - 1], cs[i]) = (cs[i], cs[i - 1]);
                (ns[i - 1], ns[i]) = (ns[i], ns[i - 1]);
            }
        }

        for (var i = cs.Count - 1; i > 0; i--)
        {
            if (cs[i] == cs[i - 1])
            {
                ns[i - 1] += ns[i];
                cs.RemoveAt(i);
                ns.RemoveAt(i);
            }
        }

        if (cs.Count <= cap) return;

        var bestGap = double.PositiveInfinity;
        var best = -1;
        for (var i = 0; i < cs.Count - 1; i++)
        {
            var gap = cs[i + 1] - cs[i];
            if (gap < bestGap)
            {
                bestGap = gap;
                best = i;
            }
        }

        var total = ns[best] + ns[best + 1];
        var t = (double)ns[best + 1] / (double)total;
        cs[best] = cs[best] * (1.0 - t) + cs[best + 1] * t;
        ns[best] = total;
        cs.RemoveAt(best + 1);
        ns.RemoveAt(best + 1);
    }

    // The exact union a Merge of two claim sets must produce: counts
    // combined at matching centers, both runs walked in order.
    private static void ExpectedUnion(List<double> ca, List<long> na, List<double> cb, List<long> nb,
                                      List<double> outC, List<long> outN)
    {
        var i = 0;
        var j = 0;
        while (i < ca.Count && j < cb.Count)
        {
            if (ca[i] == cb[j])
            {
                outC.Add(ca[i]);
                outN.Add(na[i] + nb[j]);
                i++;
                j++;
            }
            else if (ca[i] < cb[j])
            {
                outC.Add(ca[i]);
                outN.Add(na[i]);
                i++;
            }
            else
            {
                outC.Add(cb[j]);
                outN.Add(nb[j]);
                j++;
            }
        }

        while (i < ca.Count)
        {
            outC.Add(ca[i]);
            outN.Add(na[i]);
            i++;
        }

        while (j < cb.Count)
        {
            outC.Add(cb[j]);
            outN.Add(nb[j]);
            j++;
        }
    }

    [Fact]
    public void Gate_BoundedHistogram_BinCountNeverExceedsCap()
    {
        foreach (var cap in new[] { 1, 2, 20 })
        {
            var xs = PropertyHelpers.UniformUnit(5 * cap + 10, 4700 + cap);
            var stat = new RunningStatistics.BoundedHistogram(cap);
            foreach (var x in xs)
            {
                stat.Fit(x);
                Assert.True(stat.NumBins <= cap, $"bins {stat.NumBins} above cap {cap} mid-stream");
                Assert.True(stat.Nobs == CountSum(stat), "mass identity mid-stream");
            }

            var batched = new RunningStatistics.BoundedHistogram(cap);
            batched.Fit(xs);
            Assert.True(batched.NumBins <= cap, "batch route above cap");
            Assert.True(batched.Nobs == CountSum(batched), "batch route mass identity");

            var weighted = new RunningStatistics.BoundedHistogram(cap);
            weighted.Fit(0.5, 100_000);
            weighted.Fit(0.75, 100_000);
            Assert.True(weighted.NumBins <= cap, "weighted route above cap");
            Assert.True(weighted.Nobs == CountSum(weighted), "weighted route mass identity");

            var chunked = new RunningStatistics.BoundedHistogram(cap);
            var half = xs.Count / 2;
            chunked.Fit(xs.Take(half));
            var tail = new RunningStatistics.BoundedHistogram(cap);
            tail.Fit(xs.Skip(half));
            chunked.InexactMerge(tail);
            Assert.True(chunked.NumBins <= cap, "merge route above cap");
            Assert.True(chunked.Nobs == CountSum(chunked), "merge route mass identity");
        }
    }

    [Fact]
    public void Gate_BoundedHistogram_MassConservationOnEveryRoute()
    {
        var streams = new List<List<double>>
        {
            PropertyHelpers.UniformUnit(400, 4701),
            PropertyHelpers.Constant(120, 3.0),
            PropertyHelpers.KappaStream(300, 1e9, 4702),
            PropertyHelpers.Constant(60, 1e300)
        };

        foreach (var xs in streams)
        {
            var stat = new RunningStatistics.BoundedHistogram(25);
            foreach (var x in xs)
            {
                stat.Fit(x);
                Assert.True(stat.Nobs == CountSum(stat), "fit route mass identity");
            }

            var weighted = new RunningStatistics.BoundedHistogram(25);
            foreach (var x in xs)
            {
                weighted.Fit(x, 4);
                Assert.True(weighted.Nobs == CountSum(weighted), "weighted route mass identity");
            }

            var batched = new RunningStatistics.BoundedHistogram(25);
            batched.Fit(xs);
            Assert.True(batched.Nobs == CountSum(batched), "batch route mass identity");

            var merged = new RunningStatistics.BoundedHistogram(25);
            merged.Fit(xs.Take(xs.Count / 2));
            var other = new RunningStatistics.BoundedHistogram(25);
            other.Fit(xs.Skip(xs.Count / 2));
            merged.InexactMerge(other);
            Assert.True(merged.Nobs == CountSum(merged), "inexact merge mass identity");

            merged.InexactMerge(other);
            Assert.True(merged.Nobs == CountSum(merged), "second inexact merge mass identity");
        }
    }

    [Fact]
    public void Gate_BoundedHistogram_ClosestPairMatchesNaiveReplay()
    {
        // Same rule, same arithmetic, same decision order: the states
        // must match bitwise, centers and counts. A drift means the
        // merge rule or the leftmost tie-break no longer follows the
        // closest-pair definition.
        var cases = new[]
        {
            (40, PropertyHelpers.UniformUnit(300, 4703)),
            (33, PropertyHelpers.KappaStream(260, 1e9, 4704)),
            (3, new List<double> { 0.0, 2.0, 4.0, 6.0, 8.0 }),
            (3, PropertyHelpers.Constant(50, 7.0)),
            (8, PropertyHelpers.Constant(60, 1e-300).Concat(PropertyHelpers.Constant(60, 1e300)).ToList())
        };

        foreach (var (cap, xs) in cases)
        {
            var stat = new RunningStatistics.BoundedHistogram(cap);
            var refCenters = new List<double>();
            var refCounts = new List<long>();
            foreach (var x in xs)
            {
                stat.Fit(x);
                ReferenceFit(refCenters, refCounts, cap, x, 1L);
            }

            Assert.True(refCenters.Count <= cap, "naive replay honored its own cap");
            Assert.True(refCenters.Count == stat.NumBins, "bin counts match the naive replay");
            Assert.True(CountsOf(stat).SequenceEqual(refCounts), "counts match the naive replay");
            Assert.True(CentersOf(stat).SequenceEqual(refCenters), "centers match bitwise the naive replay");
            Assert.True(stat.Nobs == CountSum(stat), "mass identity after replay");
        }
    }

    [Fact]
    public void Gate_BoundedHistogram_QuantileAndCdfWithinBand()
    {
        // A skewed seeded stream: a lognormal, dense near zero with a
        // long tail. The sketch's own Cdf readout, evaluated at the
        // stream's true quartiles, must answer near the quartile
        // fractions within the straddling-mass band, and the Quantile
        // readout must be consistent with the Cdf at its own median.
        PropertyHelpers.Seed(4705);
        var xs = new List<double>(2000);
        for (var i = 0; i < 2000; i++) xs.Add(Math.Exp(PropertyHelpers.NextNormal()));

        var sketch = new RunningStatistics.BoundedHistogram(50);
        foreach (var x in xs) sketch.Fit(x);

        var sorted = new List<double>(xs);
        sorted.Sort();
        var band = CdfBand(sketch);

        foreach (var (p, q) in new[]
        {
            (0.25, sorted[(int)(0.25 * (sorted.Count - 1))]),
            (0.5, sorted[(int)(0.5 * (sorted.Count - 1))]),
            (0.75, sorted[(int)(0.75 * (sorted.Count - 1))])
        })
        {
            var answer = sketch.Cdf(q);
            Assert.True(Math.Abs(answer - p) <= band,
                        PropertyHelpers.Describe($"Cdf at true {p} quartile", p, answer));
        }

        // Consistency of the readout pair: the Cdf at the sketch's own
        // quantile answers at that probability within the same band.
        var median = sketch.Median;
        Assert.True(Math.Abs(sketch.Cdf(median) - 0.5) <= band, "Quantile and Cdf disagree at the median");
        Assert.True(median >= sketch.Min && median <= sketch.Max, "median outside the stream's extremes");

        // The extremes are exact for the stream, and the quantile
        // endpoints read the extreme centers.
        Assert.True(sorted[0] == sketch.Min, "Min exact");
        Assert.True(sorted[sorted.Count - 1] == sketch.Max, "Max exact");
        Assert.True(CentersOf(sketch).First() == sketch.Quantile(0.0), "Quantile(0) is the lowest center");
        Assert.True(CentersOf(sketch).Last() == sketch.Quantile(1.0), "Quantile(1) is the highest center");
    }

    [Fact]
    public void Gate_BoundedHistogram_MeanWithinBand()
    {
        // The mean of the bins approximates the stream's mean. On
        // uniform data the drift stays under two bin gaps — 0.05 of a
        // unit span at a cap of 40 — and on an offset stream the drift
        // is measured in the spread, not in the huge offset, so the
        // band below uses the spread the data itself carries.
        var xs = PropertyHelpers.UniformUnit(800, 4706);
        var sketch = new RunningStatistics.BoundedHistogram(40);
        foreach (var x in xs) sketch.Fit(x);
        Assert.True(Math.Abs(sketch.Mean - PropertyHelpers.MeanReference(xs)) <= 0.05,
                    $"uniform-data mean drift: mean {sketch.Mean}, reference {PropertyHelpers.MeanReference(xs)}");

        var offset = PropertyHelpers.OffsetSpread(800, 1e6, 1.0, 4707);
        var offsetSketch = new RunningStatistics.BoundedHistogram(40);
        foreach (var x in offset) offsetSketch.Fit(x);
        var offsetError = Math.Abs(offsetSketch.Mean - PropertyHelpers.MeanReference(offset));
        Assert.True(offsetError <= 0.05,
                    $"offset-data mean drift: error {offsetError}, band 0.05 spread");
        Assert.True(double.IsFinite(offsetSketch.Mean), "mean readout not finite on offset data");
    }

    [Fact]
    public void Gate_BoundedHistogram_WeightedFitEqualsLoop()
    {
        // Below the cap both routes must match bitwise: same centers,
        // same counts.
        var xs = PropertyHelpers.UniformUnit(40, 4708);
        var loop = new RunningStatistics.BoundedHistogram(64);
        var weighted = new RunningStatistics.BoundedHistogram(64);
        foreach (var x in xs)
        {
            for (var i = 0; i < 3; i++) loop.Fit(x);
            weighted.Fit(x, 3);
        }

        Assert.True(CentersOf(loop).SequenceEqual(CentersOf(weighted)),
                    "below-cap weighted route differs from the loop");
        Assert.True(CountsOf(loop).SequenceEqual(CountsOf(weighted)),
                    "below-cap weighted route counts differ from the loop");
        Assert.True(loop.Nobs == CountSum(weighted), "weighted route mass identity");

        // Past the cap the two routes can differ by one merge decision.
        // Both sketches then stand for the same stream, and the band on
        // their agreement is the straddling-mass allowance.
        var cap = 12;
        var tight = PropertyHelpers.UniformUnit(60, 4709);
        var loopTight = new RunningStatistics.BoundedHistogram(cap);
        var weightedTight = new RunningStatistics.BoundedHistogram(cap);
        foreach (var x in tight)
        {
            for (var i = 0; i < 3; i++) loopTight.Fit(x);
            weightedTight.Fit(x, 3);
        }

        var nobs = loopTight.Nobs;
        var band = (2.0 * Math.Max(MaxBinCount(loopTight), MaxBinCount(weightedTight)) + 2.0) / nobs;
        foreach (var x in CentersOf(loopTight))
        {
            var gap = Math.Abs(loopTight.Cdf(x) - weightedTight.Cdf(x));
            Assert.True(gap <= band, $"weighted and loop sketches disagree at center {x}: gap {gap}, band {band}");
        }

        foreach (var x in CentersOf(weightedTight))
        {
            var gap = Math.Abs(loopTight.Cdf(x) - weightedTight.Cdf(x));
            Assert.True(gap <= band, $"loop and weighted sketches disagree at weighted center {x}: gap {gap}, band {band}");
        }

        Assert.True(nobs == CountSum(weightedTight), "loop and weighted sketches cover the same mass");
    }

    [Fact]
    public void Gate_BoundedHistogram_BatchEqualsLoopBitwise()
    {
        // The base class folds a batch into a fresh sketch and merges it
        // into an empty one; the merge copies the claims, so the batch
        // state must match the per-observation loop bitwise, even past
        // the cap.
        var xs = PropertyHelpers.UniformUnit(90, 4710);
        var loop = new RunningStatistics.BoundedHistogram(20);
        var batch = new RunningStatistics.BoundedHistogram(20);
        foreach (var x in xs) loop.Fit(x);
        batch.Fit(xs);
        Assert.True(CentersOf(loop).SequenceEqual(CentersOf(batch)), "batch centers differ from the loop");
        Assert.True(CountsOf(loop).SequenceEqual(CountsOf(batch)), "batch counts differ from the loop");

        var pairs = new List<KeyValuePair<double, long>>();
        foreach (var x in xs) pairs.Add(new(x, 1L));
        var pairBatch = new RunningStatistics.BoundedHistogram(20);
        pairBatch.Fit(pairs);
        Assert.True(CentersOf(loop).SequenceEqual(CentersOf(pairBatch)), "pair batch centers differ from the loop");
        Assert.True(CountsOf(loop).SequenceEqual(CountsOf(pairBatch)), "pair batch counts differ from the loop");
    }

    [Fact]
    public void Gate_BoundedHistogram_BatchFitAtCapFollowsSingleFitRule()
    {
        // A receiver already at its cap must accept a batch the same way it accepts
        // single fits: insert each value and merge the closest pair when the cap is
        // crossed, instead of rejecting the whole batch through Merge.
        var valueHistogram = new RunningStatistics.BoundedHistogram(2);
        valueHistogram.Fit(0.0);
        valueHistogram.Fit(1.0);
        Assert.True(2 == valueHistogram.NumBins, "precondition: value receiver at cap");

        valueHistogram.Fit(new[] { 2.0 });
        Assert.True(2 == valueHistogram.NumBins, "value batch crossed the cap");
        Assert.True(3 == valueHistogram.Nobs, "value batch lost observations");
        Assert.True(valueHistogram.Nobs == CountSum(valueHistogram), "value batch mass identity");

        var valueLoop = new RunningStatistics.BoundedHistogram(2);
        valueLoop.Fit(0.0);
        valueLoop.Fit(1.0);
        valueLoop.Fit(2.0);
        Assert.True(CentersOf(valueHistogram).SequenceEqual(CentersOf(valueLoop)),
                    "value batch centers differ from single fits");
        Assert.True(CountsOf(valueHistogram).SequenceEqual(CountsOf(valueLoop)),
                    "value batch counts differ from single fits");

        var pairHistogram = new RunningStatistics.BoundedHistogram(2);
        pairHistogram.Fit(0.0);
        pairHistogram.Fit(1.0);
        Assert.True(2 == pairHistogram.NumBins, "precondition: pair receiver at cap");

        pairHistogram.Fit(new[] { new KeyValuePair<double, long>(2.0, 1L) });
        Assert.True(2 == pairHistogram.NumBins, "pair batch crossed the cap");
        Assert.True(3 == pairHistogram.Nobs, "pair batch lost observations");
        Assert.True(pairHistogram.Nobs == CountSum(pairHistogram), "pair batch mass identity");
        Assert.True(CentersOf(pairHistogram).SequenceEqual(CentersOf(valueLoop)),
                    "pair batch centers differ from single fits");
        Assert.True(CountsOf(pairHistogram).SequenceEqual(CountsOf(valueLoop)),
                    "pair batch counts differ from single fits");

        // A longer batch past the cap follows the same insert-and-merge path as
        // single fits.
        var xs = PropertyHelpers.UniformUnit(60, 4721);
        var loop = new RunningStatistics.BoundedHistogram(7);
        var atCap = new RunningStatistics.BoundedHistogram(7);
        foreach (var x in xs)
        {
            loop.Fit(x);
            if (atCap.Nobs < 10) atCap.Fit(x);
        }
        atCap.Fit(xs.Skip(10));
        Assert.True(CentersOf(atCap).SequenceEqual(CentersOf(loop)), "long batch centers differ from the loop");
        Assert.True(CountsOf(atCap).SequenceEqual(CountsOf(loop)), "long batch counts differ from the loop");
    }

    [Fact]
    public void Gate_BoundedHistogram_BatchFitValidationIsAllOrNothing()
    {
        var histogram = new RunningStatistics.BoundedHistogram(2);
        histogram.Fit(0.0);
        histogram.Fit(1.0);
        var beforeCenters = CentersOf(histogram);
        var beforeCounts = CountsOf(histogram);
        var beforeNobs = histogram.Nobs;

        Assert.Throws<ArgumentNullException>(() => histogram.Fit((IEnumerable<double>)null));
        Assert.Throws<ArgumentNullException>(() => histogram.Fit((IEnumerable<KeyValuePair<double, long>>)null));
        Assert.Throws<ArgumentException>(() => histogram.Fit(new[] { 2.0, double.NaN }));
        Assert.Throws<ArgumentException>(() => histogram.Fit(new[] { 2.0, double.PositiveInfinity }));
        Assert.Throws<ArgumentException>(() => histogram.Fit(new[]
        {
            new KeyValuePair<double, long>(2.0, 1L),
            new KeyValuePair<double, long>(double.NaN, 1L)
        }));
        Assert.Throws<ArgumentOutOfRangeException>(() => histogram.Fit(new[]
        {
            new KeyValuePair<double, long>(2.0, 1L),
            new KeyValuePair<double, long>(3.0, -1L)
        }));

        Assert.True(CentersOf(histogram).SequenceEqual(beforeCenters), "rejected batch touched the centers");
        Assert.True(CountsOf(histogram).SequenceEqual(beforeCounts), "rejected batch touched the counts");
        Assert.True(histogram.Nobs == beforeNobs, "rejected batch touched the count");
    }

    [Fact]
    public void Gate_BoundedHistogram_MergeRejectsUnfitClaimsWithoutLeak()
    {
        var cap = 50;
        var a = new RunningStatistics.BoundedHistogram(cap);
        foreach (var x in PropertyHelpers.UniformUnit(30, 4711)) a.Fit(x);
        var b = new RunningStatistics.BoundedHistogram(cap);
        foreach (var x in PropertyHelpers.UniformUnit(30, 4712)) b.Fit(x);

        // Thirty bins against thirty disjoint bins at a cap of 50: the
        // union cannot fit, so Merge must throw and leave the receiver
        // exactly alone — bins, counts, Nobs and the mass identity.
        var receiver = a.Clone();
        Assert.Throws<ArgumentException>(() => receiver.Merge(b));
        Assert.True(CentersOf(receiver).SequenceEqual(CentersOf(a)), "rejected merge touched the bins");
        Assert.True(CountsOf(receiver).SequenceEqual(CountsOf(a)), "rejected merge touched the counts");
        Assert.True(a.Nobs == receiver.Nobs, "rejected merge touched the count");
        Assert.True(receiver.Nobs == CountSum(receiver), "mass identity after rejection");

        // A cap mismatch is an error too, and it also leaves the
        // receiver alone.
        var wrongCap = new RunningStatistics.BoundedHistogram(cap + 10);
        foreach (var x in PropertyHelpers.UniformUnit(30, 4713)) wrongCap.Fit(x);
        var receiver2 = a.Clone();
        Assert.Throws<ArgumentException>(() => receiver2.Merge(wrongCap));
        Assert.True(a.Nobs == receiver2.Nobs, "cap-mismatched merge touched the count");
        Assert.True(receiver2.Nobs == CountSum(receiver2), "mass identity after cap-mismatch rejection");

        // The opt-in approximation accepts the pair: mass, cap and the
        // exact extremes survive.
        var receiver3 = a.Clone();
        receiver3.InexactMerge(b);
        Assert.True(receiver3.NumBins <= cap, "inexact merge above cap");
        Assert.True(receiver3.Nobs == CountSum(receiver3), "inexact merge mass identity");
        Assert.True(Math.Min(a.Min, b.Min) == receiver3.Min, "merge lost the minimum");
        Assert.True(Math.Max(a.Max, b.Max) == receiver3.Max, "merge lost the maximum");
    }

    [Fact]
    public void Gate_BoundedHistogram_ExactMergeUnionAssociativeAndCommutative()
    {
        // On the pairs Merge accepts, the merge is the union of the
        // two claim sets: exact, commutative and associative, bitwise,
        // because every center's count is a sum of the same integers
        // and integer addition is bitwise commutative and associative.
        var cap = 100;
        var a = new RunningStatistics.BoundedHistogram(cap);
        foreach (var x in PropertyHelpers.UniformUnit(25, 4714)) a.Fit(x);
        var b = new RunningStatistics.BoundedHistogram(cap);
        foreach (var x in PropertyHelpers.UniformUnit(25, 4715)) b.Fit(x);
        var c = new RunningStatistics.BoundedHistogram(cap);
        foreach (var x in PropertyHelpers.UniformUnit(25, 4716)) c.Fit(x);

        var ab = a.Clone();
        ab.Merge(b);
        Assert.True(a.Nobs + b.Nobs == ab.Nobs, "exact merge count identity");

        var expectedCenters = new List<double>();
        var expectedCounts = new List<long>();
        ExpectedUnion(CentersOf(a), CountsOf(a), CentersOf(b), CountsOf(b), expectedCenters, expectedCounts);
        Assert.True(CentersOf(ab).SequenceEqual(expectedCenters), "exact merge is not the union of the claims");
        Assert.True(CountsOf(ab).SequenceEqual(expectedCounts), "exact merge lost or double-counted a claim");

        var ba = b.Clone();
        ba.Merge(a);
        Assert.True(CentersOf(ba).SequenceEqual(CentersOf(ab)), "exact merge is not commutative");
        Assert.True(CountsOf(ba).SequenceEqual(CountsOf(ab)), "exact merge counts are not commutative");

        var abc = ab.Clone();
        abc.Merge(c);
        var bc = b.Clone();
        bc.Merge(c);
        var a_bc = a.Clone();
        a_bc.Merge(bc);
        Assert.True(CentersOf(abc).SequenceEqual(CentersOf(a_bc)), "exact merge is not associative");
        Assert.True(CountsOf(abc).SequenceEqual(CountsOf(a_bc)), "exact merge counts are not associative");
        Assert.True(abc.Nobs == a_bc.Nobs, "exact merge counts differ between association orders");
    }

    [Fact]
    public void Gate_BoundedHistogram_InexactMergeOrderTolerantAndWithinBand()
    {
        // The approximate merge replays the source's bins through the
        // receiver's closest-pair rule, so the bin-level result depends
        // on replay order. What must survive in both orders: the count,
        // the cap, the mass identity and the Cdf within the straddling
        // band against the whole stream's own quartiles.
        PropertyHelpers.Seed(4717);
        var xs = new List<double>(1200);
        for (var i = 0; i < 1200; i++) xs.Add(Math.Exp(PropertyHelpers.NextNormal()));

        var whole = new RunningStatistics.BoundedHistogram(30);
        foreach (var x in xs) whole.Fit(x);

        var sorted = new List<double>(xs);
        sorted.Sort();

        var chunks = new List<List<double>>
        {
            xs.Take(400).ToList(),
            xs.Skip(400).Take(400).ToList(),
            xs.Skip(800).ToList()
        };

        var forward = new RunningStatistics.BoundedHistogram(30);
        foreach (var chunk in chunks)
        {
            var sketch = new RunningStatistics.BoundedHistogram(30);
            foreach (var x in chunk) sketch.Fit(x);
            forward.InexactMerge(sketch);
        }

        var backward = new RunningStatistics.BoundedHistogram(30);
        for (var k = chunks.Count - 1; k >= 0; k--)
        {
            var sketch = new RunningStatistics.BoundedHistogram(30);
            foreach (var x in chunks[k]) sketch.Fit(x);
            backward.InexactMerge(sketch);
        }

        foreach (var merged in new[] { forward, backward, whole })
        {
            Assert.True((long)xs.Count == merged.Nobs, "merged sketch lost observations");
            Assert.True(merged.NumBins <= 30, "merged sketch above cap");
            Assert.True(merged.Nobs == CountSum(merged), "merged sketch mass identity");

            var band = CdfBand(merged);
            foreach (var (p, q) in new[]
            {
                (0.25, sorted[(int)(0.25 * (sorted.Count - 1))]),
                (0.5, sorted[(int)(0.5 * (sorted.Count - 1))]),
                (0.75, sorted[(int)(0.75 * (sorted.Count - 1))])
            })
            {
                var answer = merged.Cdf(q);
                Assert.True(Math.Abs(answer - p) <= band,
                            $"merged sketch Cdf at true {p} quartile of the whole stream: answer {answer}, band ±{band}");
            }
        }

        Assert.True(forward.Nobs == backward.Nobs, "merge direction changed the count");
    }

    [Fact]
    public void Gate_BoundedHistogram_CapOneAndTiesAndConstantStreams()
    {
        // A cap of one keeps a single bin at a running weighted mean of
        // everything fitted; the convex combination keeps it finite and
        // within a tiny tolerance of the reference mean.
        var xs = PropertyHelpers.UniformUnit(200, 4718);
        var single = new RunningStatistics.BoundedHistogram(1);
        foreach (var x in xs) single.Fit(x);
        Assert.True(1 == single.NumBins, "cap one left more than one bin");
        Assert.True((long)xs.Count == CountSum(single), "cap one mass identity");
        Assert.True(PropertyHelpers.Within(PropertyHelpers.MeanReference(xs), single.Bins.First().Center, 1e-10),
                    "cap one center drifted from the running mean");

        // Equal gaps must merge the leftmost pair, exactly where the
        // definition says.
        var tieCap = 3;
        var ties = new[] { 0.0, 2.0, 4.0, 6.0, 8.0 };
        var tieStat = new RunningStatistics.BoundedHistogram(tieCap);
        foreach (var x in ties) tieStat.Fit(x);
        // After {0,2,4,6} the leftmost pair merges to center 1; fitting
        // 8 then merges (4,6) — the strict minimum gap 2, not the 3.
        Assert.True(CentersOf(tieStat).SequenceEqual(new[] { 1.0, 5.0, 8.0 }.ToList()),
                    "tie-breaking chose the wrong pair on equidistant data");
        Assert.True(CountsOf(tieStat).SequenceEqual(new[] { 2L, 2L, 1L }.ToList()),
                    "tie-breaking chose the wrong counts on equidistant data");
        Assert.True(5 == tieStat.Nobs, "tie stream count");

        // A constant stream folds into one bin at that value, whatever
        // the cap: the duplicate rule increments in place.
        var constant = new RunningStatistics.BoundedHistogram(3);
        foreach (var x in PropertyHelpers.Constant(100, 7.0)) constant.Fit(x);
        Assert.True(1 == constant.NumBins, "constant stream left more than one bin");
        Assert.True(CentersOf(constant).SequenceEqual(new[] { 7.0 }.ToList()), "constant stream center drifted");
        Assert.True(100 == CountSum(constant), "constant stream mass identity");
    }

    [Fact]
    public void Gate_BoundedHistogram_ExtremeMagnitudesStayFinite()
    {
        // Streams at 1e-300 and 1e300: the count-weighted center update
        // is the convex combination, whose terms are each bounded by the
        // extreme centers, so no update and no readout may leave the
        // finite doubles. The raw formula (c1 * n1 + c2 * n2) / (n1 + n2)
        // would overflow here; the class must not.
        var tiny = PropertyHelpers.Constant(800, 1e-300);
        var huge = PropertyHelpers.Constant(800, 1e300);
        var stream = tiny.Concat(huge);

        var wide = new RunningStatistics.BoundedHistogram(8);
        foreach (var x in stream) wide.Fit(x);
        Assert.True(2 == wide.NumBins, "extreme clusters should stay apart at cap 8");
        Assert.True(CentersOf(wide).SequenceEqual(new[] { 1e-300, 1e300 }.ToList()),
                    "extreme centers drifted without any merge");
        Assert.True(1600 == CountSum(wide), "extreme mass identity at cap 8");
        Assert.True(double.IsFinite(wide.Mean), "mean readout not finite at cap 8");
        Assert.True(double.IsFinite(wide.Median), "median readout not finite at cap 8");
        Assert.True(double.IsFinite(wide.Quantile(0.99)), "high quantile not finite at cap 8");

        var single = new RunningStatistics.BoundedHistogram(1);
        foreach (var x in stream) single.Fit(x);
        Assert.True(1 == single.NumBins, "cap one at extremes must hold one bin");
        var center = single.Bins.First().Center;
        Assert.True(double.IsFinite(center) && !double.IsNaN(center),
                    "the convex combination blew up where the raw formula would overflow");
        Assert.True(1600 == CountSum(single), "cap one extreme mass identity");

        // The mean of two clusters, half the mass each, is the midpoint
        // of the two magnitudes to high relative accuracy.
        var mean = wide.Mean;
        var reference = PropertyHelpers.MeanReference(stream.ToList());
        Assert.True(PropertyHelpers.Within(reference, mean, 1e-12),
                    PropertyHelpers.Describe("extreme-mix mean", reference, mean));
    }

    [Fact]
    public void Gate_BoundedHistogram_EdgesFollowCenterConvention()
    {
        // The edges bracket every center: bin i sits between edges i
        // and i + 1, the interior edges are the midpoints, and the
        // outermost edges are the extreme centers, OnlineStats.jl's
        // convention.
        var stat = new RunningStatistics.BoundedHistogram(20);
        foreach (var x in PropertyHelpers.UniformUnit(100, 4719)) stat.Fit(x);

        var edges = stat.Edges;
        var centers = CentersOf(stat);
        Assert.True(centers.Count + 1 == edges.Length, "one edge per bin plus one");
        Assert.True(centers.First() == edges[0], "first edge sits at the lowest center");
        Assert.True(centers.Last() == edges[edges.Length - 1], "last edge sits at the highest center");

        for (var i = 1; i < centers.Count; i++)
        {
            Assert.True(edges[i] >= centers[i - 1] && edges[i] <= centers[i],
                        $"interior edge {i} outside the centers it separates");
        }

        for (var i = 0; i < centers.Count; i++)
        {
            Assert.True(edges[i] <= centers[i] && centers[i] <= edges[i + 1],
                        $"bin {i} outside its own edge interval");
        }

        // An empty histogram has no edges.
        var fresh = new RunningStatistics.BoundedHistogram(20);
        Assert.True(0 == fresh.Edges.Length, "an empty histogram has no edges");
    }

    [Fact]
    public void Gate_BoundedHistogram_ResetCloneAndEmptyReadouts()
    {
        var xs = PropertyHelpers.UniformUnit(60, 4720);
        var stat = new RunningStatistics.BoundedHistogram(15);
        foreach (var x in xs) stat.Fit(x);

        // A clone must carry the source bitwise: same centers, same
        // counts, same Nobs.
        var clone = stat.Clone();
        Assert.True(CentersOf(clone).SequenceEqual(CentersOf(stat)), "clone lost the centers");
        Assert.True(CountsOf(clone).SequenceEqual(CountsOf(stat)), "clone lost the counts");
        Assert.True(stat.Nobs == clone.Nobs, "clone lost the count");

        // The clone is independent: later fits move nothing of the
        // source.
        var statCenters = CentersOf(stat);
        var statCounts = CountsOf(stat);
        clone.Fit(0.5, 9);
        Assert.True(CentersOf(stat).SequenceEqual(statCenters), "fitting the clone touched the source bins");
        Assert.True(CountsOf(stat).SequenceEqual(statCounts), "fitting the clone touched the source counts");
        Assert.True(stat.Nobs == CountSum(stat), "source untouched after clone fit");
        Assert.True(clone.Nobs == CountSum(clone), "clone holds its own mass");

        stat.Reset();
        Assert.True(0 == stat.Nobs, "reset left a count");
        Assert.True(0 == stat.NumBins, "reset left bins");
        Assert.True(0 == CountSum(stat), "reset left mass");
        Assert.True(double.IsNaN(stat.Mean), "mean of an empty histogram is not NaN");
        Assert.True(double.IsNaN(stat.Median), "median of an empty histogram is not NaN");
        Assert.True(double.IsNaN(stat.Quantile(0.3)), "quantile of an empty histogram is not NaN");
        Assert.True(double.IsNaN(stat.Cdf(0.5)), "cdf of an empty histogram is not NaN");

        // Only finite observations are data: the bins carry mass places,
        // so NaN and infinity are caller errors, and so are negative
        // counts.
        var freshStat = new RunningStatistics.BoundedHistogram(15);
        Assert.Throws<ArgumentException>(() => freshStat.Fit(double.NaN));
        Assert.Throws<ArgumentException>(() => freshStat.Fit(double.PositiveInfinity));
        Assert.Throws<ArgumentException>(() => freshStat.Fit(double.NegativeInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => freshStat.Fit(0.5, -1));
        freshStat.Fit(0.5, 0);
        Assert.True(0 == freshStat.Nobs, "a zero count fitted nothing");
        Assert.True(0 == freshStat.NumBins, "a zero count created no bin");
        freshStat.UncheckedFit(0.5, 0);
        Assert.True(0 == freshStat.Nobs, "a zero unchecked count fitted nothing");
        Assert.True(0 == freshStat.NumBins, "a zero unchecked count created no bin");
    }
}
