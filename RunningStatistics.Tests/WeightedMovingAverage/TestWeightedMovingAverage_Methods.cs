using System;
using System.Collections.Generic;
using Xunit;

namespace RunningStatistics.Tests.WeightedMovingAverage;

public partial class TestWeightedMovingAverage
{
    // The references are from-scratch two-pass computations over the window the
    // statistic should hold: the ramp sum i·x_i with the newest observation at
    // weight k, divided by the weight triangle k(k + 1)/2. The production class
    // recomputes exactly this at readout, so the tight bands below also catch a
    // future running-sum implementation as it starts to drift.

    private static List<double> WindowValues(RunningStatistics.WeightedMovingAverage stat)
    {
        return new List<double>(stat.Window);
    }

    private static bool WindowEquals(RunningStatistics.WeightedMovingAverage stat, List<double> wholeStream)
    {
        var actual = WindowValues(stat);
        var want = new List<double>();
        var start = Math.Max(0, wholeStream.Count - stat.WindowSize);
        for (var i = start; i < wholeStream.Count; i++) want.Add(wholeStream[i]);
        if (actual.Count != want.Count) return false;
        for (var i = 0; i < actual.Count; i++)
        {
            if (actual[i] != want[i]) return false;
        }

        return true;
    }

    private static List<double> Tail(List<double> xs, int count)
    {
        var tail = new List<double>();
        var start = Math.Max(0, xs.Count - count);
        for (var i = start; i < xs.Count; i++) tail.Add(xs[i]);
        return tail;
    }

    private static double WmaReference(List<double> window)
    {
        var sum = 0.0;
        var compensation = 0.0;
        for (var j = 0; j < window.Count; j++)
        {
            var term = (j + 1.0) * window[j];
            var t = sum + term;
            if (Math.Abs(sum) >= Math.Abs(term)) compensation += (sum - t) + term;
            else compensation += (term - t) + sum;
            sum = t;
        }

        var k = (double)window.Count;
        return (sum + compensation) / (k * (k + 1.0) / 2.0);
    }

    [Fact]
    public void Gate_WeightedMovingAverage_MatchesTwoPassReference()
    {
        // The readout must equal the ramp-weighted average of the current
        // window, for several window sizes and several data shapes.
        foreach (var windowSize in new[] { 3, 8, 40 })
        {
            var xs = PropertyHelpers.NormalSamples(300, 25.0, 4.0, 2026_1128L + windowSize);
            var stat = new RunningStatistics.WeightedMovingAverage(windowSize);
            foreach (var x in xs) stat.Fit(x);

            var reference = WmaReference(Tail(xs, windowSize));
            Assert.True(Math.Abs(stat.Value - reference) <= 1e-12 * Math.Abs(reference),
                        $"window {windowSize}: {PropertyHelpers.Describe("value vs ramp reference", reference, stat.Value)}");

            var offset = PropertyHelpers.OffsetSpread(250, 1e6, 2.0, 2026_1128L + windowSize);
            var kappaStat = new RunningStatistics.WeightedMovingAverage(windowSize);
            foreach (var x in offset) kappaStat.Fit(x);
            var kappaReference = WmaReference(Tail(offset, windowSize));
            Assert.True(Math.Abs(kappaStat.Value - kappaReference) <=
                        1e-12 * Math.Abs(kappaReference),
                        $"window {windowSize}, kappa 1e6: {PropertyHelpers.Describe("value vs ramp reference", kappaReference, kappaStat.Value)}");
        }
    }

    [Fact]
    public void Gate_WeightedMovingAverage_WindowHoldsLastN()
    {
        // After mixed fit shapes the window must be exactly the last
        // min(Nobs, window) observations of the stream, oldest first, and it
        // must never exceed the window.
        const int windowSize = 5;
        var stream = new List<double>();
        var stat = new RunningStatistics.WeightedMovingAverage(windowSize);

        foreach (var x in PropertyHelpers.UniformUnit(3, 4026_1129L))
        {
            stat.Fit(x);
            stream.Add(x);
        }

        var batch = PropertyHelpers.UniformUnit(3, 4126_1129L);
        stat.Fit(batch);
        stream.AddRange(batch);
        Assert.True(WindowEquals(stat, stream), "batch fit moved the window off the stream tail");

        stat.Fit(99.0, 7);
        for (var j = 0; j < 7; j++) stream.Add(99.0);
        Assert.True(WindowEquals(stat, stream), "the weighted fit lost the run of 99s at the tail");

        stat.Fit(1.25);
        stream.Add(1.25);
        stat.Fit(2.5);
        stream.Add(2.5);
        Assert.True(WindowEquals(stat, stream),
                    "single fits after the weighted fit left the window wrong");
        Assert.Equal(15, stat.Nobs);

        var reference = WmaReference(WindowValues(stat));
        Assert.True(Math.Abs(stat.Value - reference) <= 1e-12 * Math.Abs(reference),
                    PropertyHelpers.Describe("value vs window contents", reference, stat.Value));

        // A weighted fit far past the window still holds at most window slots.
        var bigFit = new RunningStatistics.WeightedMovingAverage(windowSize);
        bigFit.Fit(7.5, 10_000);
        Assert.Equal(10_000, bigFit.Nobs);
        Assert.Equal(windowSize, CountOf(bigFit.Window));
        foreach (var v in bigFit.Window) Assert.Equal(7.5, v);
    }

    [Fact]
    public void Gate_WeightedMovingAverage_PartialWindowPolicy()
    {
        // A partially filled window averages over what it has: weights 1..k
        // for the k observations fitted, divided by k(k + 1)/2.
        var stat = new RunningStatistics.WeightedMovingAverage(5);
        stat.Fit(4.0);
        Assert.Equal(4.0, stat.Value);

        stat.Fit(-1.0);
        Assert.True(Math.Abs(stat.Value - (4.0 + 2.0 * -1.0) / 3.0) <= 1e-12,
                    PropertyHelpers.Describe("two observations", (4.0 + 2.0 * -1.0) / 3.0, stat.Value));

        stat.Fit(0.5);
        var three = (4.0 + 2.0 * -1.0 + 3.0 * 0.5) / 6.0;
        Assert.True(Math.Abs(stat.Value - three) <= 1e-12,
                    PropertyHelpers.Describe("three observations", three, stat.Value));

        Assert.Equal(3, CountOf(stat.Window));

        // The same policy after a reset: the window refills from nothing.
        stat.Reset();
        Assert.Equal(double.NaN, stat.Value);
        Assert.Equal(0, CountOf(stat.Window));
        stat.Fit(-2.0, 2);
        var two = (1.0 * -2.0 + 2.0 * -2.0) / 3.0;
        Assert.True(Math.Abs(stat.Value - two) <= 1e-12 * Math.Abs(two),
                    PropertyHelpers.Describe("weighted pair after reset", two, stat.Value));
        Assert.Equal(2, CountOf(stat.Window));
    }

    [Fact]
    public void Gate_WeightedMovingAverage_DriftOverLongStream()
    {
        // A long seeded stream at kappa 1e6: the readout must still match a
        // from-scratch pass over the final window. A running weighted sum
        // updated at every fit accumulates error over the stream's length and
        // fails these bands; the ring recomputation cannot drift.
        const int windowSize = 100;
        const int total = 100_000;
        var data = PropertyHelpers.OffsetSpread(total, 1e6, 1.0, 2026_1130L);

        var plain = new RunningStatistics.WeightedMovingAverage(windowSize);
        foreach (var x in data) plain.Fit(x);
        Assert.Equal(total, plain.Nobs);
        var reference = WmaReference(Tail(data, windowSize));
        Assert.True(Math.Abs(plain.Value - reference) <= 1e-10 * Math.Abs(reference),
                    $"100k stream drift: {PropertyHelpers.Describe("value vs from-scratch window pass", reference, plain.Value)}");

        // A weighted jump of 30,000 copies ends the window on the constant:
        // the eviction path ran 30,000 times and every slot must land exact.
        var jumped = new RunningStatistics.WeightedMovingAverage(windowSize);
        for (var i = 0; i < 40_000; i++) jumped.Fit(data[i]);
        jumped.Fit(-1e6, 30_000);
        Assert.Equal(70_000, jumped.Nobs);
        Assert.Equal(-1e6, jumped.Value);
        var window = WindowValues(jumped);
        Assert.Equal(windowSize, window.Count);
        foreach (var v in window) Assert.Equal(-1e6, v);
        Assert.True(Math.Abs(jumped.Value - WmaReference(window)) <=
                    1e-10 * 1e6, "constant window readout vs ramp reference");
    }

    [Fact]
    public void Gate_WeightedMovingAverage_MergeMatchesConcatenation()
    {
        // Same window: the merge replays the other's window, and the merged
        // window equals what a single statistic fitted with both streams
        // end to end would read - bitwise, because both keep the same values
        // in the same order and the readout is the same compensated pass.
        const int windowSize = 8;
        var chunkA = PropertyHelpers.UniformUnit(20, 5026_1129L);
        var chunkB = PropertyHelpers.NormalSamples(13, -8.0, 2.5, 5126_1129L);

        var a = new RunningStatistics.WeightedMovingAverage(windowSize);
        var b = new RunningStatistics.WeightedMovingAverage(windowSize);
        foreach (var x in chunkA) a.Fit(x);
        foreach (var x in chunkB) b.Fit(x);

        var whole = new List<double>(chunkA);
        whole.AddRange(chunkB);
        var sequential = new RunningStatistics.WeightedMovingAverage(windowSize);
        foreach (var x in whole) sequential.Fit(x);

        var merged = a.Clone();
        merged.Merge(b);
        Assert.Equal(sequential.Value, merged.Value);
        Assert.Equal(33, merged.Nobs);
        Assert.True(WindowEquals(merged, whole),
                    "the merged window is not the tail of the concatenated stream");

        // An incompatible merge throws and leaves this statistic alone.
        var otherWindow = new RunningStatistics.WeightedMovingAverage(12);
        foreach (var x in chunkB) otherWindow.Fit(x);
        var valueBefore = a.Value;
        Assert.Throws<ArgumentException>(() => a.Merge(otherWindow));
        Assert.Equal(valueBefore, a.Value);
        Assert.Equal(20, a.Nobs);

        // Empty merges are identities on both sides.
        var filled = new RunningStatistics.WeightedMovingAverage(windowSize);
        foreach (var x in chunkA) filled.Fit(x);
        var before = filled.Value;
        var fresh = new RunningStatistics.WeightedMovingAverage(windowSize);
        filled.Merge(fresh);
        Assert.Equal(before, filled.Value);
        var receiver = new RunningStatistics.WeightedMovingAverage(windowSize);
        receiver.Merge(filled);
        Assert.Equal(before, receiver.Value);
        Assert.Equal(filled.Nobs, receiver.Nobs);
    }

    [Fact]
    public void Gate_WeightedMovingAverage_InexactMergeReplay()
    {
        // Different windows: the replay keeps the last observations of the
        // two streams end to end, over this statistic's window size, and that
        // readout is still exact for the concatenated stream.
        var chunkA = PropertyHelpers.UniformUnit(20, 5226_1129L);
        var chunkB = PropertyHelpers.NormalSamples(40, 3.0, 1.25, 5326_1129L);

        var small = new RunningStatistics.WeightedMovingAverage(6);
        foreach (var x in chunkA) small.Fit(x);
        var large = new RunningStatistics.WeightedMovingAverage(15);
        foreach (var x in chunkB) large.Fit(x);

        small.InexactMerge(large);
        var whole = new List<double>(chunkA);
        whole.AddRange(chunkB);
        var expected = WmaReference(Tail(whole, 6));
        Assert.True(Math.Abs(small.Value - expected) <=
                    1e-12 * Math.Abs(expected),
                    $"replay across windows: {PropertyHelpers.Describe("replay vs concatenated tail", expected, small.Value)}");
        Assert.Equal(60, small.Nobs);
        Assert.Equal(6, CountOf(small.Window));

        // The other statistic keeps its own state.
        Assert.Equal(40, large.Nobs);

        // Same window: InexactMerge is the exact merge.
        var a = new RunningStatistics.WeightedMovingAverage(9);
        foreach (var x in chunkA) a.Fit(x);
        var b = new RunningStatistics.WeightedMovingAverage(9);
        foreach (var x in chunkB) b.Fit(x);
        var viaExact = a.Clone();
        viaExact.Merge(b);
        var viaInexact = a.Clone();
        viaInexact.InexactMerge(b);
        Assert.Equal(viaExact.Value, viaInexact.Value);
    }

    [Fact]
    public void Gate_WeightedMovingAverage_InexactMergeNarrowSourceKeepsDocumentedTail()
    {
        // A source window narrower than the receiver's cannot replay observations
        // it never kept. The merged window is then the receiver's kept tail
        // followed by the source's kept tail, and the count still adds exactly.
        const int receiverWindow = 12;
        const int sourceWindow = 4;
        var receiverStream = PropertyHelpers.UniformUnit(20, 5426_1129L);
        var sourceStream = PropertyHelpers.NormalSamples(40, -2.0, 1.0, 5526_1129L);

        var receiver = new RunningStatistics.WeightedMovingAverage(receiverWindow);
        foreach (var x in receiverStream) receiver.Fit(x);
        var source = new RunningStatistics.WeightedMovingAverage(sourceWindow);
        foreach (var x in sourceStream) source.Fit(x);

        receiver.InexactMerge(source);

        var expected = new List<double>();
        expected.AddRange(receiverStream.GetRange(receiverStream.Count - (receiverWindow - sourceWindow), receiverWindow - sourceWindow));
        expected.AddRange(sourceStream.GetRange(sourceStream.Count - sourceWindow, sourceWindow));

        Assert.Equal(receiverStream.Count + sourceStream.Count, receiver.Nobs);
        Assert.True(WindowEquals(receiver, expected), "the merged window is not the documented kept-tail join");
        var reference = WmaReference(expected);
        Assert.True(Math.Abs(receiver.Value - reference) <= 1e-12 * Math.Abs(reference),
                    $"the readout is not the ramp average of the merged window: {PropertyHelpers.Describe("value vs merged window", reference, receiver.Value)}");
    }

    [Fact]
    public void Gate_WeightedMovingAverage_DegeneratePaths()
    {
        // Too-few-observation readouts report NaN; the window grows from
        // empty; reset and clone keep the window honest.
        var fresh = new RunningStatistics.WeightedMovingAverage(4);
        Assert.Equal(double.NaN, fresh.Value);
        fresh.Fit(2.0, 0);
        fresh.Fit(new List<double>());
        Assert.Equal(double.NaN, fresh.Value);
        Assert.Equal(0, fresh.Nobs);
        Assert.Equal(0, CountOf(fresh.Window));

        var stat = new RunningStatistics.WeightedMovingAverage(4);
        var xs = PropertyHelpers.OffsetSpread(10, 1e8, 3.0, 2026_1127L);
        foreach (var x in xs) stat.Fit(x);

        var clone = stat.Clone();
        Assert.Equal(stat.Nobs, clone.Nobs);
        Assert.Equal(stat.Value, clone.Value);
        Assert.Equal(stat.WindowSize, clone.WindowSize);
        var empty = stat.CloneEmpty();
        Assert.Equal(stat.WindowSize, empty.WindowSize);
        Assert.Equal(double.NaN, empty.Value);

        // The clone continues on its own stream and reads its own tail.
        clone.Fit(1.5);
        clone.Fit(-2.5, 2);
        var extended = new List<double>(xs);
        extended.Add(1.5);
        extended.Add(-2.5);
        extended.Add(-2.5);
        var expected = WmaReference(Tail(extended, 4));
        Assert.True(Math.Abs(clone.Value - expected) <= 1e-12 * Math.Abs(expected),
                    "the clone reads its extended tail, not the original's");

        // The original is untouched by the clone's fits.
        var originalExpected = WmaReference(Tail(xs, 4));
        Assert.True(Math.Abs(stat.Value - originalExpected) <=
                    1e-12 * Math.Abs(originalExpected),
                    "the original kept its own window");
    }
}
