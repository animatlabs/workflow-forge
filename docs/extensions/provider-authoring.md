---
title: Authoring a persistence provider
description: The IWorkflowPersistenceProvider contract — serialization, optimistic concurrency versions, reserved property keys, and retention/cleanup for custom storage backends.
---

# Authoring a persistence provider

WorkflowForge ships snapshots, middleware, and orchestration — **you** supply the storage behind [`IWorkflowPersistenceProvider`](#the-three-method-contract). This page is the contract a provider author needs: what to persist, how versions work, which property keys are reserved, and what the engine expects around cleanup and multi-host operation.

The same provider backs three consumers: per-operation **checkpoints** (Persistence middleware), **recovery** (Recovery extension), and **instance orchestration** (Instances extension).

## The three-method contract

```csharp
public interface IWorkflowPersistenceProvider
{
    Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken ct = default);
    Task<WorkflowExecutionSnapshot?> TryLoadAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken ct = default);
    Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken ct = default);
}

public sealed class WorkflowExecutionSnapshot
{
    public Guid FoundryExecutionId { get; set; }
    public Guid WorkflowId { get; set; }
    public string WorkflowName { get; set; }
    public int NextOperationIndex { get; set; }          // index N means operation N is next
    public Dictionary<string, object?> Properties { get; set; }
}
```

Rules the engine relies on:

- **One snapshot per key.** The key is the `(FoundryExecutionId, WorkflowId)` pair. Saving again replaces the previous snapshot — there is no version history (the old `MaxVersions` option was removed in 2.2.0 as unimplementable on this contract).
- **`SaveAsync` is called after every operation** when the Persistence middleware is attached, and once more after compensation when post-compensation checkpointing is enabled. It must be safe to call repeatedly with the same key.
- **`TryLoadAsync` returns `null`** when nothing is stored — never throws for a missing key.
- **`DeleteAsync` may ignore a missing key.** The engine calls it on workflow completion when `DeleteSnapshotOnWorkflowComplete` is enabled.
- **Round-trip fidelity is yours.** `Properties` is `Dictionary<string, object?>`; the engine does not prescribe a serialization format. Whatever you store must come back with the same keys and values the resume path can consume (see [Serialization](#serialization)).

## Serialization

You control the storage format and schema. The snapshot carries no schema version — if you need migrations, version your rows/documents yourself.

- **Store what resume needs, not the whole foundry.** The middleware already filters run-scoped and error keys before saving (see [Reserved keys](#reserved-property-keys)); keep payloads small on your side too.
- **Preserve CLR types where you can.** Resume replays stored operation outputs (`Operation.{index}:{id}.Output`) and user properties back into the foundry. If your store serializes to JSON, values come back as `JsonElement`, and code that stored an `int` or a `List<string>` will not get those types back. The engine tolerates `JsonElement` for its own bookkeeping keys, but **user code that reads restored properties must tolerate your representation** — or your provider should rehydrate concrete types on load.
- **Never persist exception objects.** The engine excludes its `Error.*` keys before saving; do not add them back.
- **`__wf_persistence_compensated_indices__` must survive the round trip.** It records which steps compensation undid so the next resume re-runs them. A JSON round trip is fine (the engine normalizes it on read); dropping the key silently reverts to skipping undone steps.

## Optimistic concurrency (optional but recommended)

Implement `IWorkflowPersistenceConditionalSave` when your store can do compare-and-swap:

```csharp
public interface IWorkflowPersistenceConditionalSave
{
    // Applies only when the stored version equals expectedVersion.
    // expectedVersion 0 means "insert only" (no snapshot may exist).
    // On success the stored version increments and the method returns true.
    Task<bool> TrySaveIfVersionAsync(WorkflowExecutionSnapshot snapshot, long expectedVersion, CancellationToken ct = default);
}
```

Who uses it:

| Caller | Guarded by conditional save | Without it |
|--------|---------------------------|-----------|
| Instances `StartAsync` (duplicate create) | Yes — insert-only at version 0 | Second start overwrites the first |
| Instances `SignalAsync` (concurrent signals) | Yes — exactly one winner; losers get `InvalidOperationException` | Last write wins, no error |
| Instances status transitions (`Completed`/`Failed`/`Waiting`) | No — plain `SaveAsync` | Last write wins |

The version lives with the provider, not in the snapshot: the Instances runner reads it via **`IWorkflowPersistenceConditionalSave.GetStoredVersionAsync`** and passes the observed value back as `expectedVersion` to `TrySaveIfVersionAsync`. Snapshot properties carry no version. Implement `GetStoredVersionAsync` to return the current stored version for the key (0 when no snapshot exists) and keep it the single source of truth; without conditional save, the runner assumes version 0 and conflict detection degrades to last-write-wins.

## Reserved property keys

The engine owns keys with the `__wf_persistence_` and `__wf_instance_` prefixes plus a set of `FoundryPropertyKeys` names. Your provider must round-trip them (except where noted) and must not give them user-facing meaning.

**Instance orchestration (Instances extension)** — round-trip all of these:

| Key | Meaning |
|-----|---------|
| `__wf_instance_orchestration__` | Marker: snapshot is instance-owned; bulk recovery must not resume it as a crashed workflow |
| `__wf_instance_status__` | `Running` / `Waiting` / `Completed` / `Failed` / `Interrupted` |
| `__wf_instance_expected_signal__` | Signal name while `Waiting` |
| `__wf_instance_workflow_name__`, `__wf_instance_workflow_version__` | Registered workflow to re-resume |
| `__wf_instance_input__` | Workflow input passed to `StartAsync` |
| `__wf_instance_signal__{name}` | Delivered signal payloads |

**Persistence middleware** — these are run-scoped; the engine filters them before save/restore, so you will not normally see them, but do not treat the prefix as user data:

| Key | Meaning |
|-----|---------|
| `__wf_persistence_failure_flush__`, `__wf_persistence_middleware_registered__`, `__wf_persistence_restored__` | Run-scoped execution state |
| `__wf_persistence_snapshot_foundry_key__`, `__wf_persistence_snapshot_workflow_key__`, `__wf_persistence_snapshot_keys_bound__`, `__wf_persistence_loaded_snapshot__` | Snapshot key bookkeeping |
| `__wf_persistence_compensated_indices__` | Indices undone by compensation — **must round-trip** |
| `__wf_persistence_resume_blocked__` | Set when compensation failed and resume is unsafe |

**Core foundry keys** — `Error.*` (`Message`, `Type`, `Exception`, `Timestamp`, `StackTrace`) are never persisted; `Operation.LastCompleted*` / `Operation.LastFailed*` progress keys are saved but not restored; `Operation.{index}:{id}.Output` outputs and `Workflow.Timeout*` bookkeeping follow the normal property path.

## Retention, TTL, and cleanup

The engine has **no built-in TTL or cleanup**:

- Per-operation checkpoints: pass `PersistenceOptions.DeleteSnapshotOnWorkflowComplete = true` (the default) to delete the snapshot when a workflow completes normally.
- Instances: orchestration snapshots are kept on purpose (`DeleteSnapshotOnWorkflowComplete = false`) so `TryGetAsync` can report terminal status — `Completed`/`Failed` snapshots **accumulate** until you call `DeleteAsync` or your own retention job removes them. Plan a TTL or archival policy in your store.
- Recovery: `IRecoveryCatalog.ListPendingAsync` returns whatever you consider pending; pruning finished snapshots is your job.

## Multi-host operation

- `RecoveryCoordinator.ResumeAllAsync` iterates the catalog **sequentially** and has no lease or claim protocol: two hosts running recovery over the same catalog can both resume the same snapshot. Partition catalogs per host, or add your own claim/lease layer in the provider.
- The Instances runner resumes **in the publishing process** (`SignalAsync` runs the continuation inline). There is no background drain worker.
- Conditional save (above) is the only cross-host conflict detection the engine performs.

## Recovery contract for provider authors

`RecoveryCoordinator`/`ForgeWithRecoveryAsync` resume by replaying the workflow from operation 0; completed operations are skipped **only** by the Persistence middleware attached to the foundry. The foundry factory passed to recovery **must** attach `UsePersistence(...)` with the same provider — without it, every operation re-executes, including ones whose side effects already happened. If you wrap or decorate a provider for recovery use, keep that wiring intact.

## Checklist

1. Implement the three methods; make `SaveAsync` idempotent per key.
2. Choose a serialization that round-trips reserved keys and operation outputs.
3. Add `IWorkflowPersistenceConditionalSave` if your store supports compare-and-swap; keep the stored version authoritative via `GetStoredVersionAsync`.
4. Decide retention: delete-on-complete vs. TTL job for instance snapshots.
5. Test with a real JSON round trip (serialize → deserialize → resume), not just in-memory references — that is where type fidelity bugs surface.

## Further reading

- [At-least-once execution and recovery]({{ "/core/at-least-once-execution/" | relative_url }})
- [Instances and external signals]({{ "/architecture/instances-and-signals/" | relative_url }})
- [Persistence extensions]({{ "/extensions/#persistence-extensions" | relative_url }})
