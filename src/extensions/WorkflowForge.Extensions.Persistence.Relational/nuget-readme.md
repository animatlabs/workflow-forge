# WorkflowForge Relational Persistence Extension

Database-agnostic relational persistence base for WorkflowForge: shared schema migrations, typed JSON snapshot serialization, optimistic-concurrency saves, and waiting-instance queries over any DbConnection. Bring your own ADO.NET driver.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Added:** database-agnostic provider base over `DbConnection`: schema migrations, typed JSON snapshot serialization, conditional saves, and waiting-instance queries. See [Relational provider README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Relational/README.md).
- **Fixed:** concurrent schema creation is guarded by a unique schema-version row; terminal save failures preserve the last driver error.
- **Fixed:** the lossy JSON fallback also handles `JsonException`, not just unsupported-type failures.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Persistence.Relational README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Relational/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Persistence.Relational
```
