# WorkflowForge Persistence Extension

Persistence extension for WorkflowForge enabling resumable workflows via a pluggable provider (bring your own storage). Zero-dependency core integration.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Added:** `BindPersistenceSnapshotKeys`, `EnableCompensationCheckpointing`, and `WorkflowPersistenceResumeBlockedException` when compensation fails and resume is unsafe.
- **Fixed:** a paused workflow is always saved, even when `PersistOnFailure` is off.
- **Changed (intentional):** resume may **re-run compensated operations**; see [at-least-once execution](https://github.com/animatlabs/workflow-forge/blob/main/docs/core/at-least-once-execution.md).
- **Changed:** the failure checkpoint now captures post-compensation state by default: it is re-saved when the foundry lease ends, so a resume re-runs steps compensation undid. `EnableCompensationCheckpointing` still saves it earlier, before `ForgeAsync` returns. Snapshots no longer persist `Error.*` failure context, and the snapshot is loaded once per run instead of once per operation.
- **Fixed:** a first-operation failure/pause checkpoint restores its snapshot properties, and the in-memory provider clones collection values instead of aliasing them.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Persistence README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Persistence
```
