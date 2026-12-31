---
name: Parity, defects, docs
overview: Fix the confirmed 2.3.0 defects across all libraries test-first, make the comparative benchmarks do and time the same work in every arm, then correct the docs. The code fixes come first so you only need one comparative re-run.
todos:
  - id: core-defects
    content: "Core and Testing: failing tests, then fix High and Medium defects"
    status: in_progress
  - id: instances-defects
    content: "Instances, Persistence, SQLite, Recovery: failing tests, then fixes, including IWorkflowInstanceQuery in the relational base"
    status: pending
  - id: resilience-defects
    content: "Resilience, Polly, Validation, Audit, DI, Serilog: failing tests, then fixes"
    status: pending
  - id: observability-defects
    content: "OpenTelemetry, Performance, HealthChecks: failing tests, then fixes"
    status: pending
  - id: remaining-review
    content: Finish reading partly covered files, keep a files-read list, and put new findings through the same process
    status: pending
  - id: comparative-parity
    content: Rework the comparative benchmarks so all arms do and time the same work, with parity tests
    status: pending
  - id: docs-samples-build
    content: Correct docs, samples, verifier, build scripts and global.json
    status: pending
  - id: gates
    content: Run tests on net48, net8.0 and net10.0, all gates, and the internal before/after benchmark check
    status: pending
  - id: user-rerun
    content: Hand over the comparative re-run command and wait for results
    status: pending
  - id: publish
    content: Extract, apply, verify, and update CHANGELOG with the new run
    status: pending
isProject: false
---

# WorkflowForge 2.3.0: defect fixes, benchmark parity and docs

## Order

```mermaid
flowchart TD
  defects["1. Defects, test first"] --> parity["2. Comparative parity"]
  parity --> docs["3. Docs, samples, scripts"]
  docs --> gates["4. Tests and gates"]
  gates --> rerun["5. You re-run the comparative suite"]
  rerun --> publish["6. Refresh published numbers"]
```

## Rules for every defect

- Write a failing test first and run it to confirm it fails for the expected reason. Then make the smallest fix and run that project's tests.
- If the test passes without a fix, the finding was wrong. I drop it and tell you.
- Public API changes are additive only. New tests follow your `MethodShould` / `MethodName_GivenCondition` layout and are parallel-safe.
- High and Medium items are all in scope. Low items are fixed where the change is small and safe; the rest are listed for you at the end.

## 1. Defects

### Core and Testing
- **Timeout overrides:** per-operation `Operation.{i}:{name}.Timeout` settings are deleted when the run starts. Keep them, as `Workflow.Timeout` already is. Fix `WorkflowFoundry.cs` and `FakeWorkflowFoundry.cs`.
- **Compensated marks:** inline operations with no restore action, and retry wrappers around them, are marked compensated, so a resume runs them again. Decide from the actual restore action or wrapped operation, not only the type (`WorkflowSmith.cs`).
- **ForEach rollback:** when one child fails or the ForEach times out, restore the children that completed, in reverse order. A pause or caller cancellation restores nothing. A real failure is no longer hidden by a pause.
- **Conditional after resume:** the branch taken is held only in memory against the foundry, so a resumed run restores the false branch. Store the decision in foundry properties so it persists.
- **Medium:** `ContinueOnError` restoring failed operations; `WorkflowCompleted` and `WorkflowFailed` both firing; SplitInput giving surplus children the whole collection; a throwing `ToString()` breaking `LoggingMiddleware`.

### Instances, Persistence, SQLite, Recovery
- **Stuck in `Running`:** move foundry, smith and workflow creation inside the guarded block, and handle a failed `Waiting` save. Add an explicit call to reclaim an instance left `Running` by a crash. It is never automatic, because a live run could look the same.
- **Instances with SQLite:** in-memory stays the default. Implement `IWorkflowInstanceQuery` in the relational base so publish and timeout expiry work when SQLite is configured. One unreadable row must not fail the whole query. Run the same instance test suite against both stores.
- **Serializer:** values that cannot be loaded back fail at save with a clear error naming the key.
- **Signals:** check the event key at delivery, and skip a waiter that has already moved on instead of throwing.
- **Recovery:** `AttemptResume = false` starts from step one; `MaxRetryAttempts` is one total.
- **Medium:** a completed run recorded as `Failed` when only the final save failed; `StartAsync` losing a generated id on failure; `ResumeAsync` restarting a wait's timeout.

### Resilience, Polly, Validation, Audit, DI, Serilog
- **Pause in the circuit breaker:** `CircuitBreakerPolicy` counts it as a failure. Treat it as neutral and release the probe slot.
- **Polly timeout:** `PollyResilienceStrategy` drops Polly's token. Add overloads that pass the token to the operation and use them internally. Document that the old overload cannot stop work that takes no token.
- **Polly options:** register `IOptions<PollyMiddlewareOptions>` so injected settings are the configured ones.
- **Medium:** transient errors not unwrapped; `MaxDelay` and validation ignored; retries against an open circuit; tags and the logging flag dropped; Serilog rejecting `Trace` and `Critical`; `InitiatedBy` recorded despite `IncludeUserContext = false`; custom audit entries not flushed; stale validation errors; lost logging scope state; the singleton smith exposing the root service provider.

### Observability
- **OpenTelemetry:** disposing one foundry's service stops metrics for others with the same name. Share the meter and activity source by reference count.
- **Medium:** GC gauge over-counting; pauses counted as failures; enabling monitoring mid-run disabling it for good; a hung health check stopping monitoring; health staying Unhealthy after the last check is removed.

## 2. Comparative parity

Only `src/benchmarks/WorkflowForge.Benchmarks.Comparative` changes.

- **Timed region, all arms:** run a prebuilt definition to completion. Host, registration and definition build move to untimed setup.
- **Elsa:** build the `Workflow` and its `WorkflowGraph` in setup, then time only `IWorkflowRunner.RunAsync(WorkflowGraph, ...)`. A probe on 3.11.3 confirmed this works.
- **Same work:** one shared step body and state class, with equal step counts. Remove WorkflowForge's extra `Task.Yield` and Workflow Core's extra initialize and complete steps.
- **Same warm-up:** one untimed run per arm before measuring.
- **Validity:** a benchmark throws if a run fails or produces the wrong result. Parity tests assert that every arm executes the same steps.
- **S6 errors:** time fault propagation only, in every arm.
- **S8 lifecycle:** the exception to the timed region, because it measures build, run and dispose. Redefine it equally and add Workflow Core.
- **S11 parallel:** no arm runs in parallel today. Rename it to fan-out/fan-in and drop `ConcurrencyLevel`.
- **S7 creation and S12 events:** the engines do different things here. Keep the results, explain the difference, and leave them out of headline ratios.

Expect WorkflowForge's lead to narrow, because Elsa's build time is currently counted against it.

## 3. Docs, samples, scripts and build

- **Correct my own error:** I wrote that every arm registers in untimed setup. That is false for Elsa today. Fix it in `apply_benchmark_docs.py`, `performance.md` and `competitive-analysis.md`.
- **Stale facts:** environment block, competitor versions, old 583x/533x figures, September numbers in the comparative README, and prose that disagrees with its tables.
- **Guides:** broken examples in `configuration.md`, `getting-started.md`, the Recovery README and the README quick starts; gaps in `provider-authoring.md`; unsupported MySQL/PostgreSQL claims.
- **Samples:** double counting in OpenTelemetry, dependent steps run in parallel in `ErrorHandlingSample`, and the menu looping at end of input.
- **Verifier:** compare every published number with the extracted JSON, and fail cleanly when CSVs are missing.
- **Build:** signing and publish loops must stop on any failure. No benchmark step is added to `build-test.yml`.
- **`global.json`:** it now requires SDK 11.0.101, but CI installs only 8.0.x and 10.0.x. This machine has only 11.0.101. Set version `10.0.100` with `rollForward: latestMajor` so both work.
- **Remaining coverage:** finish reading the files earlier passes only partly covered (internal benchmark bodies, core tests, persistence middleware, full docs set). Keep a files-read list and put new findings through the same test-first process.

## 4. Tests and gates

- Full test suite on net48, net8.0 and net10.0. The last review ran only net8.0.
- Release build, all samples, packaging smoke test, and the doc and hygiene scripts.
- A short before/after check of the internal benchmarks, because core code changes.

## 5. Your re-run

- I give you the exact command once the gates pass. Only the comparative suite is needed for the parity change.
- If the before/after check shows core performance moved, I will tell you which internal suites also need a re-run.

## 6. Publish

- Run extract, apply and verify, then update `CHANGELOG.md`. Only the new comparative run and the December internal run are published. No September data and no 2.2.0 comparison.
- Nothing is committed or pushed until you ask.

## Decision to confirm

- **An operation that cancels itself, such as an HTTP timeout:** today it skips rollback and `WorkflowFailed`, and `docs/core/foundry-lifetime.md` describes that. I plan to treat it as a failure that compensates. Cancellation requested by the caller stays non-compensating. This changes behavior, so it goes in the CHANGELOG. Tell me if you want the current behavior kept.
