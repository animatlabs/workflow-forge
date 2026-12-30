# WorkflowForge.Extensions.Persistence.Relational

Database-agnostic persistence provider base for WorkflowForge, built on `System.Data.Common` (`DbConnection`). It implements `IWorkflowPersistenceProvider` and `IWorkflowPersistenceConditionalSave` once, correctly, so a concrete provider only supplies connections and (optionally) SQL dialect tweaks. No ORM, no locking in process — concurrent-writer correctness comes from single-statement conditional updates, so the same database safely serves multiple processes.

[![NuGet](https://img.shields.io/nuget/v/WorkflowForge.Extensions.Persistence.Relational.svg)](https://www.nuget.org/packages/WorkflowForge.Extensions.Persistence.Relational/)

## Install

```bash
dotnet add package WorkflowForge.Extensions.Persistence.Relational
```

Targets .NET Standard 2.0 or later. For a ready-made SQLite provider, see [WorkflowForge.Extensions.Persistence.Sqlite](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Sqlite/README.md).

## What the base provides

| Capability | Details |
|---|---|
| Schema + migrations | `EnsureSchemaCreatedAsync` creates the snapshots table (migration 1) and tracks applied versions in a schema-version table. Override `Migrations` to append later migrations. |
| Typed JSON snapshots | Properties serialize with their .NET type (`RelationalSnapshotSerializer`): an `int` stays an `int`, `DateTimeOffset` keeps its offset, `JsonElement` stays a `JsonElement`. |
| Conditional saves | `TrySaveIfVersionAsync` / `GetStoredVersionAsync` implement the `IWorkflowPersistenceConditionalSave` contract; the stored version is the single source of truth. |
| Waiting-instance queries | `FindWaitingAsync` / `FindByStatusAsync` list snapshots by promoted status, so operators can find instances paused on a signal. |
| Connection handling | The base opens one connection per operation and disposes it; derived classes only implement `CreateConnection`. |

## Authoring a provider

Subclass `RelationalWorkflowPersistenceProviderBase` and return your database's connection:

```csharp
using System.Data.Common;
using WorkflowForge.Extensions.Persistence.Relational;

public sealed class MyDatabasePersistenceProvider : RelationalWorkflowPersistenceProviderBase
{
    private readonly string _connectionString;

    public MyDatabasePersistenceProvider(string connectionString) => _connectionString = connectionString;

    protected override DbConnection CreateConnection() => new MyDbConnection(_connectionString);
}
```

The defaults target dialects with `CREATE TABLE IF NOT EXISTS` and `LIMIT` support (SQLite, MySQL, PostgreSQL). For other dialects override the SQL hooks:

- `ParameterPrefix` — parameter marker (`@` by default).
- `LimitClause(maxResults)` — e.g. `FETCH FIRST n ROWS ONLY`.
- `CreateSnapshotsTableSql` / `CreateSchemaVersionTableSql` — bootstrap DDL.
- `Migrations` — append `RelationalMigration` entries after version 1.

### Schema

```sql
CREATE TABLE IF NOT EXISTS workflow_snapshots (
  foundry_execution_id TEXT NOT NULL,
  workflow_id          TEXT NOT NULL,
  workflow_name       TEXT NOT NULL,
  next_operation_index INTEGER NOT NULL,
  properties_json     TEXT NOT NULL,   -- typed JSON (per-property type + value)
  status              TEXT NULL,       -- promoted status property, for queries
  version             INTEGER NOT NULL, -- optimistic-concurrency version
  updated_at_utc      TEXT NOT NULL,
  PRIMARY KEY (foundry_execution_id, workflow_id)
);
```

`RelationalPersistenceOptions.StatusPropertyKey` (default `__wf_instance_status__`, the Instances extension's reserved status key) selects which snapshot property is promoted to the `status` column. Set it to `null` to disable promotion.

### Version semantics

`SaveAsync` upserts and increments the stored version. `TrySaveIfVersionAsync` applies only when the stored version equals `expectedVersion` (a missing row matches only `0`) and increments it on success. `GetStoredVersionAsync` returns the stored version, or `0` when no row exists — callers must read the version from the provider, never from snapshot properties. These are the semantics `WorkflowInstanceRunner` relies on to reject duplicate starts and pick a single winner among concurrent signals.

### Serialization semantics

Snapshots serialize via `RelationalSnapshotSerializer`: each property stores its assembly-qualified type name plus JSON. Values System.Text.Json cannot represent fall back lossily to `ToString()`. A type that fails to resolve on load (renamed class, different `System.Text.Json` version) degrades to its raw JSON string rather than failing the load. Reserved keys (`__wf_instance_*`, `__wf_persistence_*`) are ordinary properties to this provider: they are stored and restored verbatim, which is exactly what the Instances and Recovery extensions require.

### Retention (TTL) semantics

WorkflowForge defines no snapshot TTL: the orchestration layer never expires rows, and `DeleteAsync` (or `PersistenceOptions.DeleteSnapshotOnWorkflowComplete`) is the only thing that removes state. The `updated_at_utc` column exists so hosts can implement retention policies with plain SQL (`DELETE ... WHERE updated_at_utc < @cutoff`) — but a policy must not delete snapshots of instances that are not in a terminal state, or a resume will behave like a fresh start.

## Use with the Instances extension

```csharp
var provider = new MyDatabasePersistenceProvider(connectionString);
var runner = new WorkflowInstanceRunner(provider, registry);
var id = await runner.StartAsync("ApproveShip", 1);          // pauses on WaitForSignal
var waiting = await ((RelationalWorkflowPersistenceProviderBase)provider).FindWaitingAsync();
await runner.SignalAsync(id, "approve", payload: "manager-ok");
```

## Links

- [SQLite provider](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Sqlite/README.md)
- [Persistence extension](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence/README.md)
- [Instances and signals](https://github.com/animatlabs/workflow-forge/blob/main/docs/architecture/instances-and-signals.md)
- [Packaging policy (why Microsoft.Data.Sqlite is never ILRepacked)](https://github.com/animatlabs/workflow-forge/blob/main/src/build/Packaging/README.md)
