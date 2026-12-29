# WorkflowForge Instances Extension

Optional instance orchestration for WorkflowForge: wait steps, external signals, and resume via IWorkflowPersistenceProvider (in-memory provider included).

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Added:** `WorkflowInstanceRunner` (persistence-backed), `WaitForSignalWorkflowOperation`, Direct and Channel signal delivery. See [Instances and signals](https://github.com/animatlabs/workflow-forge/blob/main/docs/architecture/instances-and-signals.md).
- **Fixed:** the runner reads the stored version before snapshot content, so a concurrent transition can no longer be overwritten with stale data.
- **Fixed:** `ResumeAsync` rejects an already-`Running` instance, cancellation during the initial snapshot load marks the instance `Interrupted`, and channel delivery drains buffered envelopes before `Dispose` returns.
- Core **additive:** `WorkflowPausedException` (pause without compensation). See [Instances and signals](https://github.com/animatlabs/workflow-forge/blob/main/docs/architecture/instances-and-signals.md).

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Instances README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Instances/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Instances
```
