# AGENTS.md

This file gives rules to automated contributors and to future sessions of
this project. The rules cover work on the `RunningStatistics` library.

## Algorithm improvements: benchmarking and regression gates

Before replacing the algorithm inside a running statistic, prove the new
algorithm is correct and not slower. Reuse these shared files rather than
rebuilding them per statistic:

- `RunningStatistics.Tests/BenchmarkHarness.cs` — timed-loop harness
  (`Measure`, `Compare`, scenario helpers) with seeded data generated
  outside the timed region.
- `RunningStatistics.Tests/PropertyHelpers.cs` — deterministic dataset
  builders, exact or two-pass reference helpers (`MomentsReference`), and
  tolerance comparisons (`Within`, `Describe`).

Measure performance in a scratch bench file, not in a committed test fact.
Do not add `Bench_*` facts; machine noise makes their bands flaky on every
`dotnet test`. Print the measured ns/obs and ratios, put that record in
your report or commit message, and delete the scratch file.

### Workflow

1. Implement the candidate in the `RunningStatistics.Tests` project before
   editing the production class. Name it `<Name>Stable` or
   `<Name>Candidate` and give it the same public surface: `Fit`, `Reset`,
   `CloneEmpty`, `Merge`, `ToString`, and the getters.
2. Pass the correctness gate before any performance claim. Compare against
   the `PropertyHelpers` reference on κ-sweep datasets (κ is the absolute
   mean divided by the spread, ratio 1 to 1e12) and these degenerate cases:
   - `Nobs` below 2 returns `NaN`.
   - The data is constant.
   - `Fit(value, count)` matches `count` single fits of that value.
   - `Merge` is associative and commutative.
   - `Clone()` returns an equivalent state.
   Record (do not assert) how badly the current implementation fails these
   same checks; that record states the claimed win.
3. Run the A/B benchmark in the scratch bench file on the same seeded
   data. Compare candidate to baseline ns per observation. Budgets:
   - `StreamFit`, 1k working set: ratio at most 1.20 (cache-resident,
     compute-bound).
   - `StreamFit`, 1M working set: ratio at most 1.05 (memory-bound,
     realistic streaming).
   - `WeightedFit`, `MergeChunks`, and `ClonePerStep`: ratio at most 1.20.
   - Readout getters: ratio at most 1.05. Claim "not slower", not
     "faster"; measurement noise is about 1%.
4. Swap the production class only after steps 2 and 3 pass. Re-run the
   scratch bench and property checks against the real class.
5. Clean up: delete the candidate class and the scratch bench file; keep
   `BenchmarkHarness.cs` and `PropertyHelpers.cs`.

### Running

```
dotnet test RunningStatistics.Tests/RunningStatistics.Tests.csproj
dotnet test RunningStatistics.Tests/RunningStatistics.Tests.csproj --filter "Gate_KappaSweep_StableWithinTolerance"
```

Or run the suite from the IDE's Unit Tests window. Gate facts use the
`Gate_` prefix. `--filter` requires the full bare method name; patterns
like `Gate_*` or `Class.*` match nothing without an error. Committed tests
hold gates only; performance claims live in reports and commit messages.

### Notes

- Do not add BenchmarkDotNet; it shells out to generate and compile harness
  code, which does not work with this project's dialect and toolchain.
- The budgets preserve big-O, O(1) state, and wall-clock parity on
  memory-bound streams, while allowing up to 20% more arithmetic in
  compute-hot loops.
- Never trade correctness for performance. Reject fallbacks that pass speed
  but fail the correctness gate (for example, Kahan-compensated raw power
  sums, which remain fragile at κ²).
- Keep 10M-sample distribution facts seeded. Never reintroduce
  `new Random()` or MathNet `dist.Sample()` in accuracy facts; both draw
  from a global unseeded RNG.
- For timing, use `new System.Diagnostics.Stopwatch()` with `Start` and
  `Stop`, and read `sw.Elapsed.TotalNanoseconds` (not `sw.Elapsed.Nanoseconds`,
  which is only the sub-second component). `Stopwatch.GetElapsedTime()` has
  no zero-argument overload in this dialect.
- The harness times both implementations through `IRunningStatistic<double>`,
  so both pay one interface dispatch per `Fit`; the reported ratio is
  conservative and understates arithmetic cost. A concrete-typed loop gives
  a tighter signal when needed.

## Documentation comments

Do not touch XML documentation comments (`///`) or `cref` references. If a
doc comment becomes inaccurate or incomplete after your change, do not edit
it. Instead, suggest the update in your report or pull request, with the
wording you want. The user decides whether to apply it.

## GitHub issue workflow

Use this workflow when you work on an issue from GitHub.

1. Create a new branch when you start work on the issue. Name it `fix/description`.
2. Commit your changes to that branch.
3. When you finish the first round of work, create a pull request.
4. Never merge a pull request. Never approve one. The user approves and
   merges it.
