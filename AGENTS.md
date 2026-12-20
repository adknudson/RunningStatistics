# AGENTS.md

Rules for automated contributors and future sessions on the `RunningStatistics`
library.

## Run unit tests

```
dotnet test RunningStatistics.Tests/RunningStatistics.Tests.csproj
```

Or run the suite from the IDE's Unit Tests window.

To run one test, give its full bare method name:

```
dotnet test RunningStatistics.Tests/RunningStatistics.Tests.csproj --filter "Gate_KappaSweep_StableWithinTolerance"
```

- Gate tests use the `Gate_` prefix.
- `--filter` does not accept wildcards like `Gate_*` or `Class.*`. It needs the
  exact method name.
- Committed tests hold correctness gates only. No timing tests.

## Benchmark harness

`RunningStatistics.Tests/BenchmarkHarness.cs` is a wall-clock timing helper
for comparing implementations in one test process. It reports nanoseconds per
observation. Build fixed-seed input data before timing. Each scenario helper
takes a factory that makes a fresh statistic (`Func<IRunningStatistic<double>>`),
the data, and a repeat count. It warms up twice and reports the fastest pass.

- `StreamFit`, `WeightedFit`, `MergeChunks`, and `ClonePerStep` time common
  workloads through `IRunningStatistic<double>`.
- `Compare(scenario, baseline, candidate)` prints the candidate/baseline ratio.
- `Measure(label, obs, repeats, pass)` times a custom workload. `pass` runs the
  whole timed work and returns a checksum to keep the work alive. The reported
  value is per observation.

```csharp
var baseline = BenchmarkHarness.StreamFit(() => new RunningStat(), data, 7);
var candidate = BenchmarkHarness.StreamFit(() => new RunningStatCandidate(), data, 7);
BenchmarkHarness.Compare("StreamFit 1k", baseline, candidate);
```

## Documentation comments

Never edit XML documentation comments (`///`) or `cref` references. If a change
makes one misleading, suggest the new wording in your report or PR. The user
decides whether to apply it. When a doc string is updated, run the new text
through @ste80-humanizer.

## GitHub issues

When you work on a GitHub issue:

1. Create a branch named `fix/description`.
2. Commit your changes to that branch.
3. Open a pull request when the first round of work is done.

Never merge or approve a pull request. The user does that.
