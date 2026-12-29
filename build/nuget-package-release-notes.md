# _default_
- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.

# WorkflowForge
- **Fixed:** recovery and `ForgeWithRecoveryAsync` propagate caller **cancellation** instead of swallowing it.
- **Fixed:** recovery rethrows failures with the **original stack trace** (`ExceptionDispatchInfo`).
- **Fixed:** operation and workflow timeout middleware cancel delay tasks when work finishes first; **negative** per-workflow/operation timeout overrides are rejected before work runs.
- **Added:** post-compensation persistence checkpointing so resume **re-runs steps undone** by `RestoreAsync`.
- **Added:** `WorkflowPausedException` for intentional pause (no compensation); used with Instances extension.
- **Changed (intentional):** cancelled recovery throws `OperationCanceledException`; resume may **repeat compensated steps** — use idempotency for side effects.
- **Added:** `ObservabilitySettings`, the shared switch type for the observability extensions. It keeps the 2.2.0 `IValidatableObject` contract and is forwarded by the Performance package.
- **Fixed:** `CompensationTriggered` reports the operation that failed in the current run and the triggering exception; `WorkflowFailed` no longer uses a previous run's failed-operation name.
- **Fixed:** `ForEach` restoration aggregates every child restore failure.
- **Fixed:** `ConsoleLogger` converts mixed positional/named templates and escaped braces correctly, and timeout middleware documents cooperative cancellation.

# WorkflowForge.Testing
- **Fixed:** `FakeWorkflowFoundry` now writes `Operation.{i}:{name}.Output`, clears stale error/timeout keys, uses the configured logger for service disposal, snapshots operations/middleware under a lock, and clears properties/event subscribers on dispose. No API changes.

# WorkflowForge.Extensions.Observability.OpenTelemetry
- **Added:** `EnableOpenTelemetryFromSettings` wires the shared `ObservabilitySettings.EnableTracing` switch.
- **Fixed:** a workflow **pause** no longer marks spans as errors; paused spans carry a `workflowforge.paused` tag.
- **Fixed:** the memory gauge disposes its `Process` handle.

# WorkflowForge.Extensions.Observability.Performance
- **Added:** `EnablePerformanceMonitoringFromSettings` wires the shared `ObservabilitySettings.EnablePerformance` switch.
- **Changed:** `ObservabilitySettings` now lives in the core `WorkflowForge` package; this package forwards the type and preserves the 2.2.0 `IValidatableObject` validation contract, so existing references keep resolving.
- **Removed:** unused public log-message and property-name constant holders.
- **Fixed:** `EnablePerformanceMonitoring` throws its documented `InvalidOperationException` when the foundry has no service store.

# WorkflowForge.Extensions.Observability.HealthChecks
- **Added:** `CreateHealthCheckServiceFromSettings` wires the shared `ObservabilitySettings.EnableHealthChecks` switch.
- **Fixed:** health-check execution propagates caller **cancellation** instead of reporting Unhealthy.
- **Fixed:** disposal no longer races an in-flight periodic check; registered checks are disposed after the active check finishes.

# WorkflowForge.Extensions.Logging.Serilog
- **Fixed:** `BeginScope` forwards caller state to Serilog, matching the MEL adapter.
- **Removed:** unused public log-message and property-name constant holders.

# WorkflowForge.Extensions.Resilience.Polly
- **Fixed:** retries no longer repeat a workflow **pause**; a pause is control flow, not a failure.
- **Fixed:** retry logging reports 1-based retry attempts.
- **Fixed:** options validation matches Polly (retry attempts 1–100, break/sampling durations at least 0.5s), timeout retries are consistent across entry points, and cancellation is rethrown without error logging.
- **Changed (intentional):** `PollyRetryOperation.RestoreAsync` bypasses the resilience pipeline so compensation is never retried, blocked by an open circuit, or timed out.

# WorkflowForge.Extensions.Persistence
- **Added:** `BindPersistenceSnapshotKeys`, `EnableCompensationCheckpointing`, and `WorkflowPersistenceResumeBlockedException` when compensation fails and resume is unsafe.
- **Fixed:** a paused workflow is always saved, even when `PersistOnFailure` is off.
- **Changed (intentional):** resume may **re-run compensated operations**; see [at-least-once execution](https://github.com/animatlabs/workflow-forge/blob/main/docs/core/at-least-once-execution.md).
- **Changed:** the failure checkpoint now captures post-compensation state by default: it is re-saved when the foundry lease ends, so a resume re-runs steps compensation undid. `EnableCompensationCheckpointing` still saves it earlier, before `ForgeAsync` returns. Snapshots no longer persist `Error.*` failure context, and the snapshot is loaded once per run instead of once per operation.
- **Fixed:** a first-operation failure/pause checkpoint restores its snapshot properties, and the in-memory provider clones collection values instead of aliasing them.

# WorkflowForge.Extensions.Persistence.Relational
- **Added:** database-agnostic provider base over `DbConnection`: schema migrations, typed JSON snapshot serialization, conditional saves, and waiting-instance queries. See [Relational provider README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Relational/README.md).
- **Fixed:** concurrent schema creation is guarded by a unique schema-version row; terminal save failures preserve the last driver error.
- **Fixed:** the lossy JSON fallback also handles `JsonException`, not just unsupported-type failures.

# WorkflowForge.Extensions.Persistence.Sqlite
- **Added:** `SqliteWorkflowPersistenceProvider` on `Microsoft.Data.Sqlite` with `CreateFileBacked` and DI registration; durable restarts and database-level optimistic concurrency for signals. See [SQLite provider README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Sqlite/README.md).

# WorkflowForge.Extensions.Persistence.Recovery
- **Fixed:** caller **cancellation** during `ForgeWithRecoveryAsync` / `RecoveryCoordinator` is no longer swallowed or turned into a fresh run.
- **Fixed:** rethrows with original stack trace on failure.

# WorkflowForge.Extensions.Instances
- **Added:** `WorkflowInstanceRunner` (persistence-backed), `WaitForSignalWorkflowOperation`, Direct and Channel signal delivery. See [Instances and signals](https://github.com/animatlabs/workflow-forge/blob/main/docs/architecture/instances-and-signals.md).
- **Fixed:** the runner reads the stored version before snapshot content, so a concurrent transition can no longer be overwritten with stale data.
- **Fixed:** `ResumeAsync` rejects an already-`Running` instance, cancellation during the initial snapshot load marks the instance `Interrupted`, and channel delivery drains buffered envelopes before `Dispose` returns.
- Core **additive:** `WorkflowPausedException` (pause without compensation). See [Instances and signals](https://github.com/animatlabs/workflow-forge/blob/main/docs/architecture/instances-and-signals.md).

# WorkflowForge.Extensions.DependencyInjection
- No code changes in **2.3.0**; re-shipped at the shared 2.3.0 version with the WorkflowForge **2.3.0** dependency.

# WorkflowForge.Extensions.Audit
- **Added:** `AuditEventType.OperationPaused` — pauses are audited as control flow, not failures.
- **Fixed:** audit write failures log the full **exception**, not only the message.
- **Fixed:** payload `ToString()` failures no longer break workflow execution, operation duration excludes audit-write latency, and every write is flushed.

# WorkflowForge.Extensions.Validation
- No code changes in **2.3.0**; re-shipped at the shared 2.3.0 version with the WorkflowForge **2.3.0** dependency.

# WorkflowForge.Extensions.Resilience
- **Added:** built-in `CircuitBreakerPolicy` configured by `CircuitBreakerSettings`, including half-open probes, state-change events and rolling failure windows.
- **Fixed:** a workflow **pause** is treated as control flow — retry strategies no longer repeat it and the circuit-breaker middleware no longer counts it as a failure.
- **Fixed:** caller **cancellation** rethrows without error logging.
- **Fixed:** exponential backoff caps the delay before conversion so large attempt counts no longer overflow.
- **Removed:** unused public log-message and property-name constant holders.