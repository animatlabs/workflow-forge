# WorkflowForge.Extensions.Persistence.Sqlite

SQLite persistence provider for WorkflowForge, built on [Microsoft.Data.Sqlite](https://learn.microsoft.com/dotnet/standard/data/sqlite/) and the [relational provider base](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Relational/README.md). Snapshots survive process restarts; concurrent signals on one instance resolve through database-level optimistic concurrency.

[![NuGet](https://img.shields.io/nuget/v/WorkflowForge.Extensions.Persistence.Sqlite.svg)](https://www.nuget.org/packages/WorkflowForge.Extensions.Persistence.Sqlite/)

## Install

```bash
dotnet add package WorkflowForge.Extensions.Persistence.Sqlite
```

Targets .NET Standard 2.0 or later. `Microsoft.Data.Sqlite` (with `SQLitePCLRaw` and the native `e_sqlite3` libraries) flows as a regular NuGet dependency — it is deliberately not ILRepacked; see the [packaging policy](https://github.com/animatlabs/workflow-forge/blob/main/src/build/Packaging/README.md).

## Quick start

```csharp
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Persistence.Sqlite;

var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked("workflows.db");
var registry = new WorkflowRegistry();
registry.Register("ApproveShip", 1, () => WorkflowForge.CreateWorkflow("ApproveShip")
    .AddOperation(new WaitForSignalWorkflowOperation("approve"))
    .AddOperation("Ship", (foundry, _) => Task.CompletedTask)
    .Build());

var runner = new WorkflowInstanceRunner(provider, registry);
var id = await runner.StartAsync("ApproveShip", 1);   // pauses on the signal

// ... process exits; a later process reopens the same file ...
var provider2 = SqliteWorkflowPersistenceProvider.CreateFileBacked("workflows.db");
var runner2 = new WorkflowInstanceRunner(provider2, registry);
await runner2.SignalAsync(id, "approve", payload: "manager-ok");   // resumes durably
```

The schema (`workflow_snapshots` + `workflow_schema_version`) is created lazily on the first operation, or explicitly with `await provider.EnsureSchemaCreatedAsync()`.

## Registration (DI)

```csharp
services.AddSqliteWorkflowPersistence("Data Source=workflows.db");
// resolves IWorkflowPersistenceProvider and IWorkflowPersistenceConditionalSave
```

## What you get

- **Durable restarts** — snapshots live in the SQLite file; a new provider and runner resume them.
- **Optimistic concurrency** — `TrySaveIfVersionAsync`/`GetStoredVersionAsync` from the relational base; exactly one concurrent signal or duplicate start wins.
- **Waiting-instance queries** — `provider.FindWaitingAsync()` lists instances paused on a signal.
- **Migrations** — versioned schema; add migrations by subclassing (see the relational README).
- **Typed snapshots** — properties round-trip as their original .NET types, including `JsonElement` payloads delivered by the Instances extension.

`CreateFileBacked` disables connection pooling so the database file can be deleted or moved on Windows, and sets a 30-second busy timeout so concurrent writers queue instead of failing. Pass your own connection string to the constructor for different settings (shared caches, read-only access).

Two caveats worth knowing:

- **Plain `Data Source=:memory:` does not work** with this provider: every operation opens its own connection, and each connection would get a fresh, empty in-memory database. Use a database file, or a shared-cache in-memory database with an anchor connection held open for the process's lifetime.
- **.NET Framework 4.8 hosts** must set a `RuntimeIdentifier` (e.g. `win-x64`) so NuGet selects the matching native `e_sqlite3` binary; without one, SQLitePCLRaw's build targets copy both the win-x86 and win-x64 binaries flat to the output and the x86 one wins, which an x64 host cannot load.

## Links

- [Relational provider base](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Relational/README.md)
- [Instances and signals](https://github.com/animatlabs/workflow-forge/blob/main/docs/architecture/instances-and-signals.md)
- [Samples 39 and 40](https://github.com/animatlabs/workflow-forge/blob/main/docs/getting-started/samples-guide.md)
