# WorkflowForge.Extensions.Persistence

Save and resume workflows through `IWorkflowPersistenceProvider`: you choose SQL, Cosmos, Redis, files, or anything else. The package ships abstractions and middleware only, no built-in database driver.

[![NuGet](https://img.shields.io/nuget/v/WorkflowForge.Extensions.Persistence.svg)](https://www.nuget.org/packages/WorkflowForge.Extensions.Persistence/)

## Install

```bash
dotnet add package WorkflowForge.Extensions.Persistence
```

Targets .NET Standard 2.0 or later.

## Recovery semantics

Persistence and recovery provide **at-least-once** execution for operations with side effects. Resume may skip completed steps or re-run steps that compensation undid. See [At-least-once execution and recovery](https://github.com/animatlabs/workflow-forge/blob/main/docs/core/at-least-once-execution.md).

## Quick Start

### 1. Implement the provider interface

```csharp
using WorkflowForge.Extensions.Persistence.Abstractions;

public class SqlPersistenceProvider : IWorkflowPersistenceProvider
{
    private readonly string _connectionString;

    public SqlPersistenceProvider(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task SaveAsync(
        WorkflowExecutionSnapshot snapshot,
        CancellationToken cancellationToken = default)
    {
        // Serialize and store the snapshot in your database
    }

    public async Task<WorkflowExecutionSnapshot?> TryLoadAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        // Load the snapshot from your database; return null if not found
    }

    public async Task DeleteAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        // Remove the snapshot from your database
    }
}
```

### 2. Enable persistence on the foundry

```csharp
using WorkflowForge;
using WorkflowForge.Extensions.Persistence;

IWorkflowPersistenceProvider provider = new SqlPersistenceProvider("Server=...");

var smith = WorkflowForge.CreateSmith();
var workflow = WorkflowForge.CreateWorkflow("MyWorkflow")
    .AddOperation(/* your operations */)
    .Build();

using var foundry = WorkflowForge.CreateFoundry("OrderService");
foundry.UsePersistence(provider);

await smith.ForgeAsync(workflow, foundry);
```

### 3. Enable with stable keys (for cross-process resume)

```csharp
using WorkflowForge.Extensions.Persistence;

var options = new PersistenceOptions
{
    InstanceId = "order-service-instance",
    WorkflowKey = "process-order-v1"
};

foundry.UsePersistence(provider, options);
```

When `InstanceId` and `WorkflowKey` are set, deterministic GUIDs are derived from those strings so the same workflow can be found across process restarts.

## Key points

- No default provider on purpose: stay storage-neutral (you implement `IWorkflowPersistenceProvider`). Beyond core, depends only on `Microsoft.Extensions.*` for options/DI.
- Checkpoints after each successful operation; resume skips completed steps via `NextOperationIndex`.
- Optional stable keys tie executions to logical instances across restarts.
- The snapshot is loaded once per run (at the first operation) and cached on the foundry, so a run costs one provider load regardless of its length.
- Safe under concurrent workflows that resolve distinct snapshot keys. Concurrent runs that share the same keys interleave checkpoints last-writer-wins; use the Instances extension or a provider with conditional saves (`IWorkflowPersistenceConditionalSave`) for same-key concurrency.

## Failure, compensation, and resume

When an operation throws, the middleware saves a failure checkpoint immediately (so a crash during compensation still leaves a checkpoint), and compensation then records what it undid on the foundry. When the foundry lease ends — the `using` block ends, or the smith returns a pooled foundry — that post-compensation state is written back to the provider, so a resume re-runs the steps compensation undid instead of silently skipping them.

`PersistenceSmithExtensions.EnableCompensationCheckpointing(smith, provider)` tightens this further: the post-compensation checkpoint is saved before `ForgeAsync` returns, closing the window between compensation completing and the lease ending. Hosts that never dispose their foundries should prefer it (or the Recovery extension, which wires it automatically).

## How it works

The `PersistenceMiddleware` wraps each operation in the pipeline:

1. **At the first operation of a run**: Calls `TryLoadAsync` once and caches the result on the foundry
2. **If snapshot exists and operation already completed**: Restores properties, skips the operation
3. **If not resumed**: Calls the next middleware/operation normally
4. **After success**: Builds a `WorkflowExecutionSnapshot` with `NextOperationIndex` incremented and calls `SaveAsync`
5. **When all operations complete**: Calls `DeleteAsync` to clean up

## Snapshot structure

```csharp
public sealed class WorkflowExecutionSnapshot
{
    public Guid FoundryExecutionId { get; set; }
    public Guid WorkflowId { get; set; }
    public string WorkflowName { get; set; }
    public int NextOperationIndex { get; set; }
    public Dictionary<string, object?> Properties { get; set; }
}
```

- `NextOperationIndex`: N means operation at index N is next; the middleware never writes the `-1` sentinel
- `Properties`: Arbitrary key-value state from `foundry.Properties`; store only what you need for resumption. Run-scoped state (current-operation index, timeout tokens) and failure context (`Error.*`) are excluded on save and restore. Progress markers (`Operation.LastCompleted*` / `Operation.LastFailed*`) are saved with the snapshot but not restored into the resumed foundry — they stay readable in the stored snapshot for inspection without misreporting the new run's progress.

## Configuration

### Via appsettings.json

```json
{
  "WorkflowForge": {
    "Extensions": {
      "Persistence": {
        "Enabled": true,
        "PersistOnOperationComplete": true,
        "PersistOnWorkflowComplete": true,
        "PersistOnFailure": true,
        "DeleteSnapshotOnWorkflowComplete": true,
        "InstanceId": "my-instance-id",
        "WorkflowKey": "my-workflow-key"
      }
    }
  }
}
```

Each trigger changes when a checkpoint is written:

| Option | Default | Effect when `true` |
|--------|---------|--------------------|
| `PersistOnOperationComplete` | `true` | A checkpoint is saved after every non-final operation. |
| `PersistOnWorkflowComplete` | `true` | A checkpoint is saved after the final operation. The resume checkpoint is deleted on completion unless `DeleteSnapshotOnWorkflowComplete` is `false`. |
| `PersistOnFailure` | `true` | A checkpoint is saved when an operation throws, with `NextOperationIndex` left at the failed operation so a resume re-runs it. |
| `DeleteSnapshotOnWorkflowComplete` | `true` | The resume checkpoint is deleted when the final operation completes. Set it to `false` to keep the completed snapshot for audit. |

### Via code

```csharp
using WorkflowForge.Extensions.Persistence;

var options = new PersistenceOptions
{
    Enabled = true,
    PersistOnOperationComplete = true,
    PersistOnWorkflowComplete = true,
    PersistOnFailure = true,
    DeleteSnapshotOnWorkflowComplete = true,
    InstanceId = "my-instance-id",
    WorkflowKey = "my-workflow-key"
};

foundry.UsePersistence(provider, options);
```

### Via dependency injection

```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WorkflowForge.Extensions.Persistence;

services.AddPersistenceConfiguration(configuration);
var options = serviceProvider.GetRequiredService<IOptions<PersistenceOptions>>().Value;
```

[Persistence configuration](https://animatlabs.com/workflow-forge/core/configuration/#persistence-extension)

## Provider interface

```csharp
public interface IWorkflowPersistenceProvider
{
    Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default);

    Task<WorkflowExecutionSnapshot?> TryLoadAsync(Guid foundryExecutionId, Guid workflowId,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid foundryExecutionId, Guid workflowId,
        CancellationToken cancellationToken = default);
}
```

## Provider semantics

Everything a provider must and need not do, in one place. The relational base package ([WorkflowForge.Extensions.Persistence.Relational](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Relational/README.md), plus the ready-made [SQLite provider](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Sqlite/README.md)) implements all of this already.

### Version semantics (optimistic concurrency)

Implement `IWorkflowPersistenceConditionalSave` when more than one caller may write the same snapshot key (the Instances extension requires it for duplicate-start rejection and single-winner signals):

- `GetStoredVersionAsync` returns the stored version, or `0` when no snapshot exists. **The provider's stored version is the single source of truth** — snapshot properties carry no version; never persist one.
- `TrySaveIfVersionAsync` applies only when the stored version equals `expectedVersion`; a missing row matches only `0`. On success the stored version increments and the method returns `true`; on mismatch it returns `false` without changing anything.
- `SaveAsync` is the unconditional path: upsert and increment. Concurrent unconditional saves to one key are last-writer-wins by design.

### Serialization semantics

Snapshot `Properties` values are `object?`. Serialize them **typed**, not with `ToString()`: store each value's .NET type alongside its JSON form so an `int` reloads as an `int`, a `DateTimeOffset` keeps its offset, and a `JsonElement` reloads as a `JsonElement` — the Instances extension reads `JsonElement` values back out of deserialized snapshots. Values System.Text.Json cannot represent may fall back lossily to `ToString()`, and an unresolvable type name on load should degrade to the raw JSON string rather than fail the load. `System.Text.Json` types cross the public API boundary, which is one reason that library is never ILRepacked.

### Reserved-key semantics

Reserved keys are ordinary properties to a provider: persist and restore them **verbatim**.

- `__wf_instance_*` (Instances): status, expected signal, workflow name/version, input, signal payloads. A provider that drops, renames, or re-types them breaks orchestration.
- `__wf_instance_orchestration__` marks a snapshot as instance-owned: bulk crash recovery must not resume it as a generic crashed workflow (`PersistenceOrchestrationMarkers.IsInstanceOrchestration`).
- `__wf_persistence_*` (run-scoped) never reach snapshots at all — the middleware filters them on save and restore.

### Retention (TTL) semantics

WorkflowForge defines **no snapshot TTL**: nothing in the orchestration layer expires a snapshot. Rows are removed only by `DeleteAsync` — which the middleware calls on workflow completion when `DeleteSnapshotOnWorkflowComplete` is `true` (the Instances extension sets it to `false` and keeps completed instance snapshots for audit). A provider may add its own retention policy (the relational schema's `updated_at_utc` column exists for `DELETE ... WHERE updated_at_utc < @cutoff` sweeps), but such a policy must not delete snapshots of instances that are not in a terminal state, or a later resume behaves like a fresh start.

## Links

- [Getting Started](https://animatlabs.com/workflow-forge/getting-started/getting-started/)
- [Configuration Guide](https://animatlabs.com/workflow-forge/core/configuration/#persistence-extension)
- [Extensions Overview](https://animatlabs.com/workflow-forge/extensions/)
- [Recovery Extension](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Recovery/README.md)
- [Relational provider base](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Relational/README.md)
- [SQLite provider](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Sqlite/README.md)
- [Sample 18: Persistence](https://github.com/animatlabs/workflow-forge/blob/main/src/samples/WorkflowForge.Samples.BasicConsole/README.md)
