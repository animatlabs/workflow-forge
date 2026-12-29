# WorkflowForge SQLite Persistence Extension

SQLite persistence provider for WorkflowForge built on Microsoft.Data.Sqlite: durable snapshots, optimistic concurrency, schema migrations, and waiting-instance queries for a single database file.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Added:** `SqliteWorkflowPersistenceProvider` on `Microsoft.Data.Sqlite` with `CreateFileBacked` and DI registration; durable restarts and database-level optimistic concurrency for signals. See [SQLite provider README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Sqlite/README.md).

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Persistence.Sqlite README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Sqlite/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Persistence.Sqlite
```
