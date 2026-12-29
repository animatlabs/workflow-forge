# WorkflowForge Audit Extension

Comprehensive audit logging extension for WorkflowForge providing detailed tracking of workflow execution, data changes, and compliance reporting.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Added:** `AuditEventType.OperationPaused` — pauses are audited as control flow, not failures.
- **Fixed:** audit write failures log the full **exception**, not only the message.
- **Fixed:** payload `ToString()` failures no longer break workflow execution, operation duration excludes audit-write latency, and every write is flushed.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Audit README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Audit/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Audit
```
