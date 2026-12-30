# WorkflowForge Persistence Recovery Extension

Recovery orchestration for WorkflowForge persistence: resume workflows from last checkpoints, with configurable retry and hooks.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Fixed:** caller **cancellation** during `ForgeWithRecoveryAsync` / `RecoveryCoordinator` is no longer swallowed or turned into a fresh run.
- **Fixed:** rethrows with original stack trace on failure.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Persistence.Recovery README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Recovery/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Persistence.Recovery
```
