# Changelog

All notable changes to WorkflowForge will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [2.3.0] - Unreleased

**SemVer:** New APIs are additive. The only removals are unused implementation-detail constant holders from extension packages (`ResilienceLogMessages`, `ResiliencePropertyNames`, `HealthCheckLogMessages`, `HealthCheckPropertyNames`, `PerformanceLogMessages`, `PerformancePropertyNames`); the two settings types that were briefly internalized (`CircuitBreakerSettings`, `ObservabilitySettings`) are public again and now wired to real behavior. Some **intentional behavior** changes are called out under *Changed* (cancellation propagation, at-least-once resume after compensation).

### Added

- Post-compensation persistence checkpointing so recovery **re-runs steps undone** by `RestoreAsync`.
- `PersistenceSmithExtensions.EnableCompensationCheckpointing` and `PersistenceExtensions.BindPersistenceSnapshotKeys`.
- `WorkflowPersistenceResumeBlockedException` when compensation fails and resume is unsafe.
- `WorkflowPausedException` (control-flow pause; smith does not run compensation).
- `AuditEventType.OperationPaused`, and a `workflowforge.paused` tag on OpenTelemetry spans.
- **`WorkflowForge.Extensions.Instances`:** `WorkflowInstanceRunner` (`StartAsync` / `SignalAsync` / `ResumeAsync`), `WaitForSignalWorkflowOperation`, Direct and Channel signal delivery; orchestration state via `IWorkflowPersistenceProvider` (default in-memory).
- **Event keys and publish fan-out:** `WaitForSignalWorkflowOperation(signalName, eventKey?)` and `WorkflowPausedException.EventKey` correlate waits by key; `WorkflowInstanceRunner.PublishSignalAsync(signalName, eventKey?, payload?)` delivers to every matching waiter under the conditional-save guard (at most one delivery per instance, concurrent publishes included) and aggregates per-waiter failures. `WorkflowSignalEnvelope.EventKey` publishes by (name, key) through Direct and Channel delivery when the instance id is empty.
- **Instance lifecycle events:** additive `Started` / `Waiting` / `SignalReceived` / `Resumed` / `Completed` / `Failed` observer events on `WorkflowInstanceRunner` with transition payloads and per-handler exception isolation.
- **Wait timeouts:** `WaitForSignalWorkflowOperation(..., waitTimeout?)` persists the deadline; `WorkflowInstanceRunner.ExpireTimedOutWaitsAsync` is a host-scheduled sweep that fails elapsed waits (no timer inside the runner).
- **`WorkflowForge.Extensions.Persistence`:** `InMemoryWorkflowPersistenceProvider`, `IWorkflowPersistenceConditionalSave` (conditional saves plus `GetStoredVersionAsync` version queries), `IWorkflowInstanceQuery` (`FindWaitingAsync` by signal name and event key, implemented by the in-memory provider), `DeleteSnapshotOnWorkflowComplete`, instance-orchestration snapshot marker for recovery.
- **`WorkflowForge.Extensions.Persistence.Relational`:** database-agnostic provider base over `DbConnection` — schema creation with versioned migrations, typed JSON snapshot serialization (per-property type names), `IWorkflowPersistenceConditionalSave` implemented with single-statement conditional updates (safe across processes), and status-filtered queries (`FindWaitingAsync` / `FindByStatusAsync`) backed by a promoted status column.
- **`WorkflowForge.Extensions.Persistence.Sqlite`:** `SqliteWorkflowPersistenceProvider` on `Microsoft.Data.Sqlite` (flowing dependency; never ILRepacked, so native `e_sqlite3` assets reach consumers), `CreateFileBacked` factory, and `AddSqliteWorkflowPersistence` DI registration. Samples 39/40 now use it; the sample-only SQLite helper is gone. .NET Framework 4.8 hosts must set a `RuntimeIdentifier` (e.g. `win-x64`) so NuGet selects the matching native binary.
- Samples 41–42: event-key publish fan-out, and Direct/Channel signal delivery with keyed publishes.
- Scheduled `security-audit.yml` workflow and in-repo `codeql.yml` analysis.
- Test projects migrated to **xUnit v3** (`xunit.v3`); `global.json` selects Microsoft.Testing.Platform for `dotnet test` on SDK 10+.
- CI runs `verify_release_consistency.py` on Linux; release pack still runs `verify_nuget_packages.py`.
- Dependabot Bundler coverage for `docs/Gemfile.lock` (security updates only).
- [At-least-once execution](docs/core/at-least-once-execution.md) documentation.
- [Persistence provider authoring guide](docs/extensions/provider-authoring.md) for implementing `IWorkflowPersistenceProvider` against the stored-version contract.
- Documentation site served flat at `animatlabs.com/workflow-forge/` with the DocFX API reference at `/workflow-forge/api/`; the navbar version badge links to GitHub Releases.
- GitHub issue templates (bug report, feature request, maintenance task) so external reports follow the same structure as maintainer issues.
- Repository hygiene check (`verify_repo_hygiene.py`) that fails CI when project artifacts are committed.

### Fixed

- **Instances:** signaling works against any `IWorkflowPersistenceConditionalSave` provider, not only the in-memory one. The runner previously read a stale concurrency-version snapshot property, so the first signal after a pause failed permanently against contract-following providers; the provider's stored version (new `GetStoredVersionAsync`) is now the single source of truth. The never-released `InstanceSnapshotKeys.ConcurrencyVersion` constant and its `__wf_instance_concurrency_version__` snapshot property are gone.
- Recovery and `ForgeWithRecoveryAsync` propagate caller **cancellation** instead of swallowing it or starting a fresh run.
- Recovery rethrows failures with the **original stack trace** (`ExceptionDispatchInfo`).
- A resumed run that fails and undoes its steps now **records which steps were undone**. Before, the next resume could skip them as finished.
- `ForgeWithRecoveryAsync` works when persistence has no explicit keys. Resumed runs save progress under the keys passed to recovery. Keys that conflict with `PersistenceOptions` now throw `InvalidOperationException`.
- Undone steps are recognised after a snapshot passes through a **JSON serializer**. An unreadable list of undone steps stops the resume instead of being ignored.
- A step that finishes as the caller cancels is **still recorded**, and a failed step is checkpointed after cancellation. A storage error while saving a failure no longer hides the step's own error.
- Re-running an undone step no longer causes **later finished steps to run again**.
- Reusing a foundry no longer compensates steps that only an **earlier run** completed.
- `EnableCompensationCheckpointing` throws when the smith already uses a **different provider** instead of silently ignoring the new one.
- Step failures keep their **original stack trace**.
- A **pause** is no longer treated as a failure. Error handling middleware does not swallow it, retries and recovery do not repeat it, circuit breakers do not count it, and it does not raise `OperationFailed`. Persistence always saves a paused workflow, even when `PersistOnFailure` is off.
- Health checks propagate **cancellation** instead of reporting Unhealthy.
- `HealthCheckService` rejects a zero or negative `checkInterval` with `ArgumentOutOfRangeException` naming the argument, instead of an unattributable error from the `Timer` constructor.
- The memory health check **disposes its `Process` handle**, so periodic checks no longer accumulate finalizable objects on long-running hosts.
- Audit write failures log the full **exception**, not only the message.
- Operation and workflow timeout middleware **cancel delay tasks** when work finishes first; **negative per-workflow/operation overrides** are rejected before work runs.
- **Core:** `Workflow.Dispose()` is best-effort and complete. A throwing operation no longer aborts disposal and leaks the operations after it; every operation gets its disposal chance, then all failures surface together as an `AggregateException`.
- **Core:** foundry and smith lifecycle contracts hardened. Queued workflows observe cancellation instead of hanging on a disposed concurrency limiter; caller cancellation is no longer recorded as an operation failure; timeout-triggered cancellation now compensates and fires `WorkflowFailed` while caller cancellation stays non-compensating; stale progress keys no longer survive foundry re-runs; only operations with a real custom restore are marked compensated, so resumes no longer skip no-op restores.
- **Core:** operation suite alignment. Action-style delegate factories pass input through so mid-chain side effects stop nulling chained data; `ForEach` aggregates every child failure into a `WorkflowOperationException` with operation context instead of surfacing only the first; `Conditional` captures its branch decision per execution so a shared instance restores the right branch on each run; typed operations accept `null` for nullable value types; delegate and action operations carry `Name`/`Id`/`ExecutionId` context in their exception envelopes.
- **Core:** logging middleware treats cancellation as control flow rather than an operation failure.
- **Instances:** concurrent `ResumeAsync` calls can no longer double-run a workflow; the transition to `Running` is a conditional save.
- **Instances:** instance status saves use conditional writes, and a cancellation arriving after completion can no longer flip a `Completed` instance to `Interrupted`.
- **Instances:** the per-run workflow is disposed so operation resources are released after each run.
- **Instances:** channel signal delivery survives throwing handlers and shutdown faults.
- **Instances:** an unreadable stored status maps to `Failed` instead of silently reporting `Running`, and reserved snapshot-key prefix scans derive from constants instead of duplicated magic strings.
- **Persistence:** the in-memory provider fixes a compare-and-swap race by replacing entries instead of mutating them, so a conditional save can no longer be lost to a concurrent writer.
- **Persistence:** snapshot loads are cut to one per run instead of one per operation, and `Error.*` failure context is excluded from checkpoints (the stored exception instance is not persistable).
- **Resilience.Polly:** the pipeline composes retry → breaker → timeout so each attempt gets its own timeout and an open circuit fast-fails instead of burning retries; breaker thresholds map to Polly's ratio model without crashing above 10; per-strategy `IsEnabled`, `BackoffType`, `UseJitter` and `MaxDelay` are honored identically at every options-driven entry point; options are validated at registration; middleware and strategies register as singletons so breaker state survives across resolutions; compensation failures map to `WorkflowOperationException` like the forward path.
- **Resilience.Polly:** the first retry waits the configured delay instead of firing immediately, and cancellation is rethrown without error-level logging.
- **Persistence.Recovery:** `AttemptResume=false` is honored instead of ignored; invalid options throw at the entry points (`ForgeWithRecoveryAsync`, `RecoveryCoordinator` construction) and at configuration binding, so `MaxRetryAttempts=0` can no longer silently skip execution; resume reuses the already-loaded snapshot instead of reading it twice.
- **Audit:** audit entries are written independently of the operation's cancellation token, so a cancelled step is still audited.
- **Samples:** persistence samples 18 and 21 pre-clean stale checkpoints; `FilePersistenceProvider` round-trips foundry properties as typed JSON; sample 40's charge assertion guards the winning resume and no longer leaks its temp database.
- **Benchmarks:** the comparative Scenario5 run reports faults and timeouts instead of silently burning the measurement window.
- **CI:** `workflow_dispatch` runs are never cancelled by newer pushes, and the SonarCloud scan always closes.
- **Core:** `ForEachWorkflowOperation`'s own timeout now surfaces as `TimeoutException` (matching the timeout middlewares), so the smith runs saga compensation instead of classifying it as caller cancellation and skipping rollback.
- **Core:** `ForEachWorkflowOperation` materializes the operations sequence once (a lazy generator can no longer pass validation and then store different or null items), rejects negative timeouts at construction, and treats `TimeSpan.Zero` as "no timeout" like its sibling middlewares.
- **Core:** `WorkflowForge.CreateSmith` no longer wraps invalid-options `ArgumentException`s in a misleading `WorkflowForgeException` ("ensure the system has sufficient resources"); invalid options surface directly, matching `CreateWorkflow`.
- **Persistence:** a run interrupted by caller cancellation resumes at the interrupted step. The failure flush previously wrote `NextOperationIndex = Operations.Count` when the foundry recorded no failure (it treats cancellation as control flow), so a resume silently completed the workflow and skipped the remaining steps.
- **Persistence:** the middleware's "legacy execution counter" fallback (a test-harness compatibility path, not a product variant) is removed; the foundry-set `CurrentOperationIndex` is the only source of the operation position, and hand-invoked middleware tests now drive that same contract.
- **Persistence.Relational:** concurrent first use applies each migration exactly once (serialized first-use check plus insert-if-not-exists version rows); duplicate version rows can no longer be written by racing creators.
- **Resilience.Polly:** `UsePollyFromSettings` maps circuit-breaker settings through the shared options path, so `MinimumThroughput` and `SamplingDuration` are honored instead of silently dropped.
- **Validation:** the documented `IgnoreValidationFailures` + `ThrowOnValidationError` conflict is now rejected at registration with `InvalidOperationException` instead of being silently accepted.
- **Observability.OpenTelemetry:** the memory gauge disposes its `Process` handle (the same leak fixed in the memory health check), and the `ArgumentNullException` for a null service name names `ServiceName`.
- **Observability.Performance:** `EnablePerformanceMonitoring` throws a descriptive `InvalidOperationException` when the foundry exposes no service store, instead of a `NullReferenceException`.
- **Persistence.Recovery:** `LogRecoveryAttempts` now actually logs each scheduled retry attempt (the option was documented but never read).
- **Testing:** `FakeWorkflowFoundry` mirrors production foundry semantics — honors `EnableOutputChaining` and `ContinueOnError` (aggregating into `AggregateException`), enforces the frozen-pipeline contract on mutators, guards against concurrent `ForgeAsync` re-entrancy, isolates event-handler exceptions, and writes/clears the same execution-progress properties as the production foundry — so tests built on it can no longer pass against behavior production does not have.
- **Core:** compensation on a reused foundry no longer trusts the previous run's `LastCompletedIndex` when workflow-level middleware fails before any operation ran (it crashed with `ArgumentOutOfRangeException` or compensated operations the current run never forged).
- **Core:** `WorkflowSmith.Dispose` is now atomic, so concurrent dispose calls cannot double-dispose user middleware.
- **Core:** `ConditionalWorkflowOperation` keys its branch decisions by foundry instance (weak references) instead of a forever-growing per-execution dictionary, so a shared operation no longer leaks entries across foundries.
- **Core:** reused foundries clear stale error/timeout properties at run start, so one run's failure context cannot leak into the next run.
- **Resilience:** `ExponentialBackoffStrategy` caps the delay before constructing the `TimeSpan`; a large attempt number no longer throws `OverflowException` before the `MaxDelay` cap applies.
- **Resilience:** added a built-in `CircuitBreakerPolicy` (rolling failure window, open duration, bounded half-open probes, state-change events) and restored `CircuitBreakerSettings` as its configuration; the base `CircuitBreakerMiddleware` is usable without a third-party policy library. Unused log-message/property-name holders were deleted.
- **Validation:** `ValidationResult.Success` no longer exposes a mutable backing list, so a cast cannot corrupt the process-wide singleton; the options-conflict docs now state that the combination is rejected.
- **Persistence:** the registration marker is run-scoped and no longer round-trips through snapshots, so a resumed foundry can be configured with a fresh provider; `EnableCompensationCheckpointing` registration is race-safe; `ResumeAllAsync` counts only snapshots it actually resumed; `ForgeWithRecoveryAsync` throws a clear `InvalidOperationException` on an instance-orchestration snapshot instead of silently executing nothing.
- **Persistence.Relational:** the `SaveAsync` retry loop now surfaces its documented terminal `InvalidOperationException` (wrapping the last driver error); schema-version rows are unique by constraint, so concurrent cross-process migration cannot insert duplicate versions.
- **Instances:** read-modify-write flows read the concurrency version before the snapshot content, so a concurrent write can no longer be overwritten by stale content (lost update); signal delivery, expiry, resume and status updates all use the version-first order.
- **Observability:** restored `ObservabilitySettings` as the shared switch type and wired it into each extension: `EnablePerformanceMonitoringFromSettings`, `CreateHealthCheckServiceFromSettings`, and `EnableOpenTelemetryFromSettings`. Also fixed the OpenTelemetry gauge and `EnablePerformanceMonitoring` guards, and `MelWorkflowForgeLogger.BeginScope` forwarding. The settings type moved into the core assembly with a type forwarder in the Performance package and retains its `IValidatableObject` validation contract, so 2.2.0 references keep resolving.
- **Samples/benchmarks:** the ForEach sample now actually feeds items to its children (and validates/skips the empty item), the OpenTelemetry sample measures a real duration, the performance sample stops truncating its MB fraction, the WorkflowCore Scenario5 fault path completes instead of burning the timeout, benchmark cleanup runs on failure, and critical benchmark exceptions are no longer swallowed.
- **Instances:** `ResumeAsync` rejects an already-`Running` instance, cancellation during the initial snapshot load marks the instance `Interrupted`, and channel delivery drains buffered envelopes before `Dispose` returns.
- **Persistence:** a first-operation failure/pause checkpoint restores its snapshot properties, the in-memory provider clones collections instead of aliasing them, and the relational serializer falls back on `JsonException` as well as unsupported types.
- **Resilience.Polly:** options validation matches Polly (retry attempts 1–100, break/sampling durations at least 0.5s), timeout retries are consistent across entry points, cancellation is not logged as an error, and compensation restores bypass the retry/breaker/timeout pipeline so they cannot be replayed.
- **Benchmarks:** the Elsa creation-overhead arm materializes its 10-activity definition through Elsa's builder, the persistence benchmark runs through `WorkflowSmith` so checkpoints occur, and the ForEach benchmarks split one child per item so collection size changes the measured work.
- **Core:** `CompensationTriggered` now reports the operation that failed in the current run and the exception that triggered compensation; `WorkflowFailed` no longer reads a failed-operation name left by a previous run on a reused foundry.
- **Core:** `ForEach` restoration aggregates every child restore failure instead of dropping all but the first; `ConsoleLogger` handles mixed positional/named placeholders and escaped braces; `DelayOperation`/`LoggingOperation` log the workflow id and the foundry execution id under separate keys.
- **Core:** `WorkflowSmith` no longer disposes caller-supplied workflow middleware, matching the foundry's ownership contract.
- **Audit:** payload `ToString()` failures no longer break workflow execution, audit-write latency is excluded from operation duration, and every write is flushed.
- **HealthChecks:** disposal waits for an in-flight periodic check instead of disposing checks mid-execution.
- **Logging.Serilog:** `BeginScope` forwards caller state, matching the MEL adapter.
- **Testing:** `FakeWorkflowFoundry` now writes `Operation.{i}:{name}.Output`, clears stale error/timeout keys, reports service-disposal failures through the configured logger, locks its operation/middleware lists, and clears properties/event subscribers on dispose.
- **Packaging/CI:** `.snupkg` symbol packages are pushed to NuGet, the XML-doc warnings-as-errors guard now evaluates after the project body, the package-closure test resolves transitive dependencies from `project.assets.json`, the docs version is checked against `Directory.Build.props`, and SonarCloud receives full history for blame.
- A census of all 695 tracked files was completed with a per-file verdict ledger; a second independent full-repo review then covered the same 695 files, and every finding from both passes is covered by regression tests and a strict build/test/docs verification pass.
- **Benchmark documentation** refreshed from December 2026 BenchmarkDotNet runs (10 iterations per job): competitive analysis, internal benchmarks (including Persistence and Instances), `docs/_includes/benchmark-data.md`, and performance overview/README sync via `scripts/extract_benchmark_docs.py`, `apply_benchmark_docs.py`, and `verify_benchmark_docs.py`. September 2026 CSV artifacts are obsolete; only the 2.3.0 publish is documented.
- Documentation accuracy sweep: corrected stale package/sample counts (16 packages, 42 samples), removed references to the deleted `benchmarks.yml` workflow and the removed `__wf_instance_concurrency_version__` property, fixed the Polly merge version (8.9.1), the saga default-restore claim, the built-in operation count, and sample 10's description; fixed XML doc comments that contradicted behavior (`ExecutionId` lifetime, shallow `Clone`, `ObjectDisposedException` claims, exception lists, `AuditDetailLevel.Standard`, `SignalName`, Serilog logger lifetime).
- Two vacuous tests replaced with real behavioral assertions (re-run of a compensated step; middleware-count reflection helper now fails loudly).

### Removed

- Unused public constant holders in extension packages: `ResilienceLogMessages`, `ResiliencePropertyNames` (Resilience and Resilience.Polly), `HealthCheckLogMessages`, `HealthCheckPropertyNames`, `PerformanceLogMessages`, and `PerformancePropertyNames`. They contained implementation-detail log/property strings with no production consumers outside their own assemblies.

### Changed

- **Intentional:** cancelled recovery and health checks throw `OperationCanceledException`.
- **Intentional:** resume may **repeat compensated steps**; use idempotency keys for side effects.
- **Intentional:** `WorkflowPausedException` is logged at information and rethrown without compensation (use Instances extension to persist wait state).
- **Intentional:** `ForEachWorkflowOperation` treats `TimeSpan.Zero` as "no timeout" (previously: immediate cancellation) and rejects negative timeouts at construction.
- **Intentional:** `WorkflowForge.CreateSmith` throws `ArgumentException` (not `WorkflowForgeException`) for invalid options, matching `CreateWorkflow`.
- **Intentional:** `UseValidation` throws `InvalidOperationException` at registration for the conflicting `IgnoreValidationFailures` + `ThrowOnValidationError` combination (previously silently accepted, behaving as "ignore").
- **Intentional:** `WorkflowForge.Testing`'s `FakeWorkflowFoundry` mirrors production foundry semantics (output chaining, `ContinueOnError` aggregation, frozen-pipeline enforcement, re-entrancy guard, event-handler isolation); tests relying on the looser fake behavior may need updating.
- Documentation corrected where 2.3.0 release claims overstated shipped behavior (docs and NuGet release notes); the ILRepack merge policy and the SQLite exclusion are documented; the build docs state that shipped libraries treat all warnings as errors.
- Sample READMEs synced to 42 samples and 16 packages (1 core + 14 extensions + 1 testing utility), with provider migration TODOs resolved.
- Repository line endings normalized via `.gitattributes`.

### Testing and CI

- Test suites strengthened across foundry, smith, builder, options, operations and packaging: concurrency tests assert peak concurrency instead of wall clock, `ForEach` throttling is pinned by peak concurrency, `ConditionalWorkflowOperation` restore routing is pinned before any execution (including after a wrapped condition failure), best-effort disposal is pinned with aggregated failures, retry failure paths and true reverse-order compensation are covered, vacuous assertions were replaced, and middleware helpers no longer shadow production types (cancellation in swallow mode covered).
- `FakeWorkflowFoundry` now executes registered middleware through the same pipeline as production foundries, and reports operation input as `InputData`.
- `ConfigureAwait(false)` removed from test method bodies to silence xUnit1030.
- Packaging guards assert notice versions and sentinel smoke output, and a clear failure is raised when packing outside `Release`.
- Dead code and unused imports removed from scripts.
- Project tracking and advisory drafts removed from the repository.

### Security

- Dependabot can refresh `docs/Gemfile.lock` (gitignored locally; applied in CI/docs builds).
- Sample app Microsoft.Extensions and `System.Text.Json` overrides raised to **10.0.16**.
- Comparative benchmarks pin `OpenTelemetry.Api` and `YamlDotNet` transitive versions.

## [2.2.0] - 2026-09-15

### Added
- **`IFoundryServices` / `Services`** on `IWorkflowExecutionContext` for foundry-scoped extension
  resources with dispose-on-lease-end semantics. `IFoundryServices` also exposes `DisposeAll()`.
- **`WorkflowForgeLoggerBase`** — optional public base class for `IWorkflowForgeLogger`
  implementations. It supplies a `MinimumLevel`-driven `IsEnabled`, and is the migration path for
  the new `IsEnabled` requirement.
- **OpenTelemetry auto-instrumentation.** `EnableOpenTelemetry` now registers
  `OpenTelemetryOperationMiddleware`, which creates one span and one set of metrics per operation.
  `CreateOpenTelemetryWorkflowMiddleware()` returns the workflow-level middleware that parents
  those spans. No instrumentation code is needed in operations.
- `docs/core/foundry-lifetime.md` and DocFX scaffold under `docfx/`.
- Central package management via `src/Directory.Packages.props`.
- Linux CI job (`build-linux`) for `net8.0` and `net10.0` on Ubuntu.
- Four samples (34–37): workflow timeout, OpenTelemetry auto-instrumentation, audit detail levels,
  and persistence triggers.

### Breaking changes
- **`IWorkflowExecutionContext.Services`** is a new interface member. Any third-party
  `IWorkflowFoundry` / `IWorkflowExecutionContext` implementation must expose
  `IFoundryServices Services`; return `new FoundryServices()` per context.
- **`IWorkflowForgeLogger.IsEnabled(WorkflowForgeLogLevel)`** is a new interface member. Custom
  loggers must implement it. Derive from `WorkflowForgeLoggerBase` to inherit an implementation.
- **`IFoundryServices.DisposeAll()`** is a new interface member.
- **The foundry disposes only what it owns.** `Reset()` and `Dispose()` no longer dispose the
  operations and middleware you pass to `AddOperation`, `ReplaceOperations`, `AddMiddleware` or
  `AddMiddlewares`; they release the references only. Register anything the foundry should tear
  down on `Services`. This fixes a `using`-scoped smith disposing an `IWorkflow`'s operations and a
  pooled foundry destroying shared middleware such as a circuit breaker after one run.
- **Removed `WorkflowForgeLoggers`** static façade (`Null`, `Console`). The type shipped in
  2.0.0–2.1.2 but was never documented; use `ConsoleLogger`, host DI, or Serilog/MEL instead
  (`CreateSmith()` already defaults to no-op logging).
- **Removed public `PropertyNameConstants` and `WorkflowLogMessageConstants`** (now internal).
- **Removed `SerilogLoggerFactory.CreateLogger(ILogger)`.** Its parameter was an internalized
  Serilog type, so the overload was not callable from outside the assembly. Use
  `CreateLogger(SerilogLoggerOptions)` or `CreateLogger(ILoggerFactory)`.
- **Removed `PersistenceOptions.MaxVersions`** and the duplicate `PersistenceMiddlewareOptions`
  type. `IWorkflowPersistenceProvider` stores one snapshot per key, so versioning was not
  implementable; the duplicate type bound the same configuration section with different defaults.
- **Removed `PollyMiddlewareOptions.RateLimiter`, `PollyRateLimiterSettings` and
  `PollyTimeoutSettings.UseOptimisticTimeout`.** Rate limiting was validated and cloned but never
  built into a pipeline, and Polly v8 timeouts are always cooperative. Bulkhead isolation and rate
  limiting have been struck from the package description and docs; neither was implemented.
- **`RecoveryCoordinator`** now requires a logger: `RecoveryCoordinator(provider, logger, options?)`.
  `ResumeAllAsync` continues past snapshots it cannot resume, and the logger is the only record.
- **`InMemoryAuditProvider(int maxEntries)`** throws `ArgumentOutOfRangeException` for values below
  one instead of silently substituting 10,000.

### Fixed
- **Retried operations no longer bypass inner middleware.** The operation pipeline advanced a cursor
  stored on a per-foundry state object, so a second `next()` call from `RetryMiddleware` or
  `CircuitBreakerMiddleware` entered with the cursor exhausted and invoked the operation directly —
  skipping timeout, logging, validation and persistence on every retried attempt. The cursor is now
  per-invocation.
- **`LoggingMiddleware` is no longer inert under default options.** Its whole body, including the
  failure `LogError`, was gated on `Trace` while `MinimumLevel` defaults to `Information`, so
  `UseLogging()` could never emit a line. The logging scope and the error path are now
  unconditional; `MinimumLevel` gates only the per-operation trace messages.
- **`WorkflowTimeoutMiddleware` now actually cancels the workflow.** Its timeout token reached
  nobody, so a 5s timeout on a 10-minute workflow threw after 10 minutes. `WorkflowSmith` now links
  the published timeout token into the token it passes to `foundry.ForgeAsync`.
- **Serilog structured properties and scopes reached no sink.** The embedded pipeline never called
  `Enrich.FromLogContext()`, so everything pushed through `LogContext` was dropped.
- **ILRepack now runs for every shipped asset.** Extensions had been multi-targeted to
  `netstandard2.0;net8.0;net10.0` while the merge scripts were gated to `netstandard2.0`, so the
  `net8.0` and `net10.0` assets shipped referencing Polly/Serilog/OpenTelemetry assemblies that were
  neither merged in nor declared as dependencies — a `FileNotFoundException` on first use. All
  extensions ship a single `netstandard2.0` asset again.
- **The `netstandard2.0` Polly asset declares its four BCL dependencies again.** Inverted conditions
  plus a shim exclusion had dropped `Microsoft.Bcl.TimeProvider`, `Microsoft.Bcl.AsyncInterfaces`,
  `System.ComponentModel.Annotations` and `System.Threading.Tasks.Extensions`, reintroducing the
  v2.1.2 defect.
- `FoundryServices.Set` is now atomic. Two concurrent calls could both dispose the same previous
  value and leave one new value neither stored nor disposed. `DisposeAll` drains instead of
  iterate-then-clear, and a `Dispose()` that throws is now logged instead of silently swallowed.
- `ForgeAsync(workflow, data)` no longer clears the caller's dictionary on return, so results are
  readable after the call.
- `EnablePerformanceMonitoring()` starts from fresh counters when re-enabled; it had kept the
  previous accumulator and discarded the new one.
- `EnableOpenTelemetry` is idempotent; it previously built a second instrument graph and disposed
  the first, silently stopping instruments already handed out.
- `DisableOpenTelemetry` now unregisters its operation middleware instead of leaving it in the
  pipeline; a later `EnableOpenTelemetry` no longer accumulates a second, inert middleware
  instance.
- `HealthCheckService` periodic checks no longer stack up when a check outlasts the interval, and
  `CreateHealthCheckService` registers the service on `foundry.Services` so its timer stops even if
  the caller forgets to dispose it.
- `RandomIntervalStrategy` synchronises the `Random` on the hot path, not just at seeding.
- `WorkflowFoundry` operation-tracking fields are read and written through `Volatile`/lock; the
  `Guid` in particular drives compensation targeting and was not read atomically.
- `InMemoryAuditProvider` evicts through a queue instead of `List.RemoveAt(0)`, which was an O(n)
  memmove on every write once at cap.
- `FakeWorkflowFoundry.Dispose()` is re-entrant.
- `WorkflowSmith` no longer clones its options twice per pooled reset.
- SourceLink supplied by the .NET SDK (removed the explicit `Microsoft.SourceLink.GitHub` reference
  that pulled vulnerable build tasks into pack).
- Operation event handlers cleared on pool reset; options cloned on reset.
- Skip copying `Properties` when `WorkflowCompleted` has no subscribers.
- Health check samples dispose `HealthCheckService`; the periodic sample awaits its monitor task
  instead of racing it against disposal.
- Comparative benchmarks scenarios 7–8 move DI setup to `SetupAsync()` for fair timing.

### Changed
- **Benchmark documentation** refreshed from September 2026 BenchmarkDotNet runs (10 iterations
  per job): competitive analysis, internal benchmarks, `docs/_includes/benchmark-data.md`, and
  summary pages aligned to the latest harness output.
- **Options that existed but did nothing are now wired.** `PersistOnOperationComplete`,
  `PersistOnWorkflowComplete` and `PersistOnFailure` each change when a checkpoint is written;
  `AuditDetailLevel` values are now distinct and `LogDataPayloads` captures input and output;
  `EnableTracing`, `EnableMetrics`, `EnableSystemMetrics` and `EnableOperationMetrics` all take
  effect; the Polly pipeline is composed from whichever of `Retry`, `Timeout` and `CircuitBreaker`
  is enabled, honouring `BackoffType`, `UseJitter`, `SamplingDuration` and `MinimumThroughput`;
  `DefaultTags` and `EnableDetailedLogging` are applied by `PollyMiddleware`.
- **`AddWorkflowForgePolly(configuration)`** defaults to `PollyMiddlewareOptions.DefaultSectionName`
  (`WorkflowForge:Extensions:Polly`). It previously defaulted to `WorkflowForge:Polly`, which no
  sample or document used, so the call silently bound defaults.
- **DI options validation is fail-fast.** `AddWorkflowForge` now calls `ValidateOnStart()`, so on a
  generic host bad configuration fails at startup rather than on first `IOptions<T>.Value`
  resolution. Adds a `Microsoft.Extensions.Hosting.Abstractions` reference to the DI extension.
- **`Observability.OpenTelemetry` no longer depends on the OpenTelemetry SDK.** It referenced no
  OpenTelemetry type; the packages are removed along with their 10.0.10 floors and
  GHSA-g94r-2vxg-569j. The package now declares `System.Diagnostics.DiagnosticSource 8.0.1` alone
  and is no longer an ILRepack package. Consumers own the SDK and subscribe with
  `.AddSource(serviceName)` / `.AddMeter(serviceName)`.
- **`Logging.Serilog` drops the unused `Serilog.Extensions.Logging` reference**, removing the last
  10.0.10 floor. Its graph is now `Microsoft.Extensions.Logging.Abstractions 8.0.2`,
  `System.Diagnostics.DiagnosticSource 8.0.1`, `System.Threading.Channels 8.0.0`.
- Shipped libraries remain **`netstandard2.0`** only.
- Clarified `Properties` vs pooled reset lifecycle, and foundry ownership, in XML documentation.

### Testing and CI
- Packaging guards now assert something. A new `PackageClosureShould` test packs the solution and
  reads the real `AssemblyRef` table of each shipped assembly, failing when a reference is neither
  merged in nor declared in the nuspec. The smoke test installs **and runs** the Polly and Serilog
  packages from a local feed. `release-pack` gained `needs: [build-linux, build-windows-net48]`.
- Added behaviour tests for every option wired above, plus resource-lifetime tests (a `WeakReference`
  across `Reset()`, a timer-holding service proven to stop firing, a throwing `Dispose()` proven to
  be reported).

### Migration
- See [Foundry lifetime](docs/core/foundry-lifetime.md) for `IFoundryServices` / `Services`, custom
  `IWorkflowFoundry` implementers, and the ownership rule.
- Custom `IWorkflowForgeLogger` implementations: derive from `WorkflowForgeLoggerBase`.
- Anything relying on the foundry disposing operations or middleware must now dispose them itself,
  or register them on `Services`.

## [2.1.2] - 2026-07-21

### Fixed
- **Resilience.Polly**: declared Polly's transitive dependencies (`Microsoft.Bcl.TimeProvider`, `Microsoft.Bcl.AsyncInterfaces`, `System.ComponentModel.Annotations`, `System.Threading.Tasks.Extensions`, and the `Microsoft.Extensions.DependencyInjection`/`Configuration` abstractions) so they flow to consumers. Previously the ILRepack-merged Polly referenced `Microsoft.Bcl.TimeProvider` but it was never declared in the package, causing a runtime `FileNotFoundException` (e.g. calling `UsePollyComprehensive` on .NET 8+).
- **Observability.OpenTelemetry** and **Logging.Serilog**: fixed the same class of missing transitive dependency (`Microsoft.Extensions.*`, `System.Diagnostics.DiagnosticSource`, `System.Threading.Channels`) for their ILRepack-merged libraries.
- **Observability.Performance**: `EnablePerformanceMonitoring()` / `GetPerformanceStatistics()` now work on standard foundries. Added `FoundryPerformanceStatistics`, `OperationStatistics`, and `PerformanceStatisticsMiddleware`; previously the API was a no-op (it required an interface nothing implemented) and always returned `null`.
- **Core**: pooled foundries no longer leak `Properties` between executions; `WorkflowFoundry.Reset()` now clears per-execution state, preventing a stale operation index from crashing compensation on a subsequent (smaller) workflow.
- **Audit**: audit entries now record the real workflow name from the foundry's current workflow instead of always `"Unknown"`.
- **Core**: lifecycle-event subscribers throwing no longer mask the workflow's real exception or abort compensation mid-loop; `WorkflowSmith.Dispose()` iterates middleware under its lock; a check-then-act race that could leak a foundry on concurrent dispose is closed.
- Guarded the ILRepack extensions so packing outside `Release` fails fast instead of shipping an unmerged package.
- **Persistence**: suppressed the SonarAnalyzer `S4790` build error on the SHA1 used to derive snapshot keys (scoped `#pragma` with rationale); SHA1 here is a non-cryptographic key digest, and changing it would break existing persisted snapshot keys.

### Changed
- Package version and shared package metadata (`Copyright`, `PackageReleaseNotes`) are centralized in `src/Directory.Build.props`; all packages release under one version. The release workflow now overrides both `Version` and `PackageVersion` so assembly and package versions stay in lockstep.
- Documentation corrected: performance-monitoring examples, false "dependency-free" claims on the Performance/Resilience extensions, and broken configuration-guide anchor links. Added `docs/RELEASING.md`.

## [2.1.1] - 2026-03-07

### Fixed
- Fixed NuGet symbol packages (.snupkg) containing no .pdb files due to `DebugType` override conflict; all projects now correctly inherit `portable` from `Directory.Build.props`
- Fixed `actions/attest-build-provenance` SHA typo in CI workflow
- Removed duplicate `.snupkg` push loop from CI publish step

### Changed
- `DebugType` property removed from individual .csproj files; centralized in `src/Directory.Build.props` as `portable`

## [2.1.0] - 2026-02-15

### Added
- Inline compensation support via optional recovery delegates (`restoreAction` / `restoreFunc`) across workflow builder and operation factory APIs
- Public operation output inspection APIs: `GetOperationOutput` and `GetOperationOutput<T>`
- Centralized build/test settings with `Directory.Build.props` and strong-name signing infrastructure
- New/reworked extension test coverage across Persistence Recovery, Resilience, HealthChecks, OpenTelemetry, Serilog, and core logger/middleware/orchestration paths
- `SerilogLoggerFactory.CreateLogger(ILoggerFactory)` bridge to integrate WorkflowForge logging with the host `Microsoft.Extensions.Logging` pipeline
- Comparative benchmarks now include .NET Framework 4.8 runtime alongside .NET 8.0 and .NET 10.0, producing full cross-runtime comparison graphs for all 12 scenarios (WorkflowForge vs WorkflowCore; Elsa skipped on net48)
- GitHub Actions build provenance attestation for `.nupkg`, `.snupkg`, and CycloneDX SBOM artifacts via Sigstore (`actions/attest-build-provenance`)
- NuGet dependency vulnerability auditing (`NuGetAudit`) on restore for configured projects; CI also runs `dotnet list package --vulnerable` on a schedule
- Dependabot configuration for automated weekly NuGet and GitHub Actions dependency update PRs
- SDK version pinning via `global.json` to prevent CI/local SDK drift
- Release process documentation (`docs/RELEASING.md`) covering prerequisites, checklist, pipeline walkthrough, attestation verification, rollback, and future signing options
- `CODE_OF_CONDUCT.md` (Contributor Covenant v2.1)

### Changed
- **Serilog extension**: Added `CreateLogger(ILoggerFactory)` overload for host MEL integration; `CreateLogger(SerilogLoggerOptions?)` remains available
- CI/CD moved to GitHub Actions with SonarCloud analysis, artifact reuse for publish, and package signing flow
- Core orchestration and operations: aligned compensation paths, defensive options cloning, stricter disposal and event cleanup, smaller mutable surface
- Middleware and persistence internals simplified with index-based operation tracking and consolidated internal key constants
- Repository-wide multi-target validation expanded to `net48`, `net8.0`, and `net10.0` across tests/samples/benchmarks
- All GitHub Actions in the CI/CD pipeline pinned to immutable commit SHAs
- Publish job now protected by a `nuget-publish` GitHub Environment requiring human approval before any push to NuGet.org
- `PublishRepositoryUrl` and `DebugType` (`portable`) centralized into `src/Directory.Build.props` so every package carries SourceLink metadata the same way
- Coverage reports uploaded as a separate retained artifact alongside test results for independent auditing

### Removed
- **BREAKING**: `SupportsRestore` removed from `IWorkflowOperation`, `IWorkflow`, and operation implementations
- **BREAKING**: `RestoreAsync` parameter renamed from `context` to `outputData`
