# WorkflowForge

A powerful, extensible workflow orchestration framework for .NET applications. WorkflowForge enables you to build, execute, and manage complex workflows with support for dependency injection, logging, resilience patterns, and comprehensive observability.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Fixed:** recovery and `ForgeWithRecoveryAsync` propagate caller **cancellation** instead of swallowing it.
- **Fixed:** recovery rethrows failures with the **original stack trace** (`ExceptionDispatchInfo`).
- **Fixed:** operation and workflow timeout middleware cancel delay tasks when work finishes first; **negative** per-workflow/operation timeout overrides are rejected before work runs.
- **Added:** post-compensation persistence checkpointing so resume **re-runs steps undone** by `RestoreAsync`.
- **Added:** `WorkflowPausedException` for intentional pause (no compensation); used with Instances extension.
- **Changed (intentional):** cancelled recovery throws `OperationCanceledException`; resume may **repeat compensated steps** — use idempotency for side effects.
- **Added:** `ObservabilitySettings`, the shared switch type for the observability extensions. It keeps the 2.2.0 `IValidatableObject` contract and is forwarded by the Performance package.
- **Fixed:** `CompensationTriggered` reports the operation that failed in the current run and the triggering exception; `WorkflowFailed` no longer uses a previous run's failed-operation name.
- **Fixed:** `ForEach` restoration aggregates every child restore failure.
- **Fixed:** `ConsoleLogger` converts mixed positional/named templates and escaped braces correctly, and timeout middleware documents cooperative cancellation.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge README](https://github.com/animatlabs/workflow-forge/blob/main/src/core/WorkflowForge/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge
```
