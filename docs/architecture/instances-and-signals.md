---
title: Instances and external signals
description: WorkflowForge.Extensions.Instances in 2.3.0 — pause/wait, SignalAsync, persistence-backed snapshots, optional Channel ingress.
---

# Instances and external signals

The **Instances** extension adds orchestration for **external signals** and **wait** steps. Instance state is stored in **`IWorkflowPersistenceProvider`** (the same abstraction as Persistence and Recovery). The parameterless `WorkflowInstanceRunner(registry)` constructor uses the in-memory provider from **WorkflowForge.Extensions.Persistence**.

## Goals

- Optional **Instances** extension; persistence comes from the **Persistence** NuGet package (transitive dependency).
- **Pause / wait** for business events without treating pause as failure or running compensation.
- **Bring-your-own** `IWorkflowPersistenceProvider` for production; in-memory default for tests and single-process demos.
- **Signal ingress**: `SignalAsync` (direct) and optional **Channel** drain for in-process producers.

## Non-goals (2.3.0)

- Hosted bus, leases, or worker product.
- Message-broker adapter packages in this release.

## Public API surface

| Assembly | Additive public API | Notes |
|----------|---------------------|--------|
| **WorkflowForge** (core) | `WorkflowPausedException` (with optional `EventKey`) | Control-flow only; smith skips compensation and rethrows. |
| **WorkflowForge.Extensions.Instances** | Registry, runner, wait operation, delivery types, lifecycle events | Depends on **Persistence** package. |
| **WorkflowForge.Extensions.Persistence** | `IWorkflowPersistenceProvider`, in-memory provider, middleware, `IWorkflowInstanceQuery` | Shared snapshot model for Instances and Recovery. |

Core does **not** expose `SignalAsync` or instance IDs. Those live on `WorkflowInstanceRunner`.

### Package dependency

Consumers install **Instances**; NuGet restores **`WorkflowForge.Extensions.Persistence`** transitively. The Instances `.nupkg` lists a package dependency on Persistence at the same sym-version — it does not ship Persistence assemblies inside the Instances package.

## Core behavior: pause without compensation

Operations may throw `WorkflowPausedException(signalName)`. The exception must reach the smith **unwrapped** (same as `OperationCanceledException`):

- `WorkflowFoundry.HandleOperationFailureAsync` rethrows pause without aggregating.
- `DelegateWorkflowOperation` / `ActionWorkflowOperation` do not wrap pause in `WorkflowOperationException`.

`WorkflowSmith` then:

1. Logs at information (not error).
2. Does **not** invoke failure handler or compensation.
3. Rethrows so the host (`WorkflowInstanceRunner`) can persist `Waiting` state.

This mirrors `OperationCanceledException` handling but is **not** cancellation.

## Components

```text
WorkflowForge.Extensions.Instances
  WorkflowRegistry              — name + version → workflow factory
  WorkflowInstanceRunner          — StartAsync, SignalAsync, PublishSignalAsync, ResumeAsync,
                                   TryGetAsync, ExpireTimedOutWaitsAsync, lifecycle events
  WaitForSignalWorkflowOperation  — optional event key + wait timeout; throws pause until payload exists
  IWorkflowSignalDelivery
    DirectWorkflowSignalDelivery  — forwards envelopes to the runner
    ChannelWorkflowSignalDelivery — bounded channel + drain loop
  WorkflowSignalEnvelope          — instance-addressed, or (name, key) publish when the id is empty
```

State is read and written through **`IWorkflowPersistenceProvider`** using a dedicated workflow snapshot id for instance orchestration (`InstancePersistence.WorkflowSnapshotId`).

### Instance metadata (on the persistence snapshot)

- `InstanceId` (`FoundryExecutionId`), `WorkflowName`, `WorkflowVersion`
- `Status`: Running | Waiting | Completed | Failed | Interrupted
- `ExpectedSignalName` when Waiting
- `ExpectedEventKey` when the wait was keyed
- `WaitingSince` (pause instant) and, for timed waits, the deadline in ticks
- Property bag: input, signal payloads (`__wf_instance_signal__*`), workflow data

The optimistic-concurrency version lives with the provider, not in the property bag: conditional-save providers expose it via `IWorkflowPersistenceConditionalSave.GetStoredVersionAsync`, and `WorkflowInstanceRecord.ConcurrencyVersion` reports it.

Reserved keys are defined in `InstanceSnapshotKeys` and `InstancePropertyKeys`.

### Execution flow

1. **StartAsync** — resolve workflow from registry, create initial snapshot, `ForgeAsync` until complete, pause, or failure.
2. **Pause** — capture properties via persistence middleware; `Waiting` + expected signal; **no throw** from `StartAsync`.
3. **SignalAsync** — validate Waiting + signal name; set payload property; optimistic update when supported; re-run workflow from the start (wait step sees payload and continues). Instance-addressed: the wait's event key is not matched.
4. **PublishSignalAsync** — look up every Waiting instance matching (signal name, event key) via `IWorkflowInstanceQuery.FindWaitingAsync`; deliver to each under the conditional-save guard (at most one delivery per instance, concurrent publishes included); aggregate per-waiter failures. A null key matches only keyless waits.
5. **ExpireTimedOutWaitsAsync** — host-scheduled sweep that fails Waiting instances whose wait timeout elapsed; no timer runs inside the runner.

### Signals are rejected, not queued

`SignalAsync` **throws `InvalidOperationException`** when the signal cannot be delivered immediately. There is no persisted event queue and no buffering: a signal that arrives while the instance is `Running`, mid-resume, waiting for a *different* name, or before the instance exists is dropped with an exception, and the caller must retry it. Only the one expected signal name can be delivered, and only while the instance is `Waiting`.

| Instance state | Signal outcome |
|---------------|----------------|
| `Waiting` for this name | Payload stored; instance resumes inline in the publishing process |
| `Waiting` for another name | Rejected (`InvalidOperationException`) |
| `Running`, `Completed`, `Failed`, `Interrupted` | Rejected — nothing is buffered for later |
| Unknown instance id | Rejected |

Consequences for callers:

- An "early" signal (sent after `StartAsync` begins but before the wait step pauses the instance) is rejected; retry it.
- Resume happens in the **publishing process** — `SignalAsync` executes the continuation synchronously before returning. There is no background worker that drains signals in another host.
- At most one signal delivery wins per wait: concurrent duplicate signals are decided by the provider's conditional save (below).

**Pairing with step checkpoints:** for side-effecting steps, enable persistence middleware on the foundry. Instance orchestration and per-operation checkpoints use the same provider; you may use one database or separate storage.

### Signal delivery

| Mode | Configuration | Behavior |
|------|---------------|----------|
| Direct | default | App calls `runner.SignalAsync` (HTTP, CLI, job). |
| Channel | optional | Producers write `WorkflowSignalEnvelope` to `ChannelWriter`; delivery type drains to `SignalAsync` or `PublishSignalAsync`. |

An envelope with an `InstanceId` is instance-addressed; an envelope with an empty id publishes by (name, key).

Use **`IWorkflowPersistenceConditionalSave`** on the provider when more than one caller may signal the same instance. The provider's stored version (exposed through `GetStoredVersionAsync`) is the single source of truth for optimistic saves; snapshot properties carry no version.

### Provider version contract (conditional save)

`SignalAsync`, duplicate `StartAsync`, and status updates are guarded by optimistic concurrency:

- Providers that implement **`IWorkflowPersistenceConditionalSave`** get real conflict detection: `TrySaveIfVersionAsync(snapshot, expectedVersion)` applies the save only when the stored version equals `expectedVersion` (`0` means "no snapshot yet"), increments the stored version on success, and returns `false` on mismatch. Concurrent duplicate signals then have exactly one winner; losers get `InvalidOperationException`.
- The provider's stored version (queried via `GetStoredVersionAsync`) is the single source of truth for optimistic saves. Snapshot properties carry no version.
- Providers that do **not** implement the interface are last-write-wins: a concurrent signal can overwrite another caller's status change without an error.

For durable state, pass a database-backed provider such as **`WorkflowForge.Extensions.Persistence.Sqlite`**'s `SqliteWorkflowPersistenceProvider` (or build one on the **`.Relational`** base); the in-memory default is lost when the process exits. The relational base also implements `IWorkflowPersistenceConditionalSave` via single-statement atomic updates and exposes `FindWaitingAsync()`.

See [Authoring a persistence provider]({{ "/extensions/provider-authoring/" | relative_url }}) for the full contract (serialization, reserved keys, TTL/cleanup).

### Lifecycle events

`IWorkflowLifecycleEvents` remain **in-process observers** (logging, metrics). They do **not** deliver or persist external signals.

The runner adds its own additive observer events — `Started`, `Waiting`, `SignalReceived`, `Resumed`, `Completed`, `Failed` (`WorkflowInstanceLifecycleEventArgs`) — with per-handler exception isolation. They observe transitions only; they are not durable waits.

## Testing

- Core: `WorkflowSmithPauseShould` — compensation not invoked on pause.
- Instances: start → wait → signal → completed; concurrency conflict on signal; Channel delivery; shared provider across runner instances.

## Quick start

```csharp
var registry = new WorkflowRegistry();
registry.Register("Demo", 1, () => /* workflow with WaitForSignalWorkflowOperation */);

var runner = new WorkflowInstanceRunner(registry);
var id = await runner.StartAsync("Demo", 1);
await runner.SignalAsync(id, "approve", payload: true);
```

Production:

```csharp
var runner = new WorkflowInstanceRunner(myProvider, registry);
```