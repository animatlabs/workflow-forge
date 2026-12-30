# WorkflowForge.Testing

Testing utilities for WorkflowForge including test doubles, fakes, and testing helpers. Provides FakeWorkflowFoundry for unit testing workflow operations without requiring the full workflow infrastructure.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Fixed:** `FakeWorkflowFoundry` now writes `Operation.{i}:{name}.Output`, clears stale error/timeout keys, uses the configured logger for service disposal, snapshots operations/middleware under a lock, and clears properties/event subscribers on dispose. No API changes.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Testing README](https://github.com/animatlabs/workflow-forge/blob/main/src/core/WorkflowForge.Testing/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Testing
```
