---
title: At-least-once execution and recovery
description: Idempotency, compensation, and what persistence and recovery guarantee after failure or restart.
---

# At-least-once execution and recovery

WorkflowForge persistence and recovery **do not** guarantee exactly-once side effects. They guarantee that workflow state can be saved and resumed so your process can continue after failure or restart.

## What resume can do

- **Skip** operations that already completed and are still valid in the snapshot.
- **Re-run** the failed step after a retry or recovery attempt.
- **Re-run** operations that were **undone** during compensation (custom `RestoreAsync`) — but **only when post-compensation checkpointing is enabled** (see below).

Treat every operation that touches the outside world (payments, email, writes to other systems) as **at-least-once**:

- Use **idempotency keys** or natural keys in your store.
- Make `RestoreAsync` undo or mark work as cancelled, not only “best effort”.
- Avoid assuming a step runs exactly once because it appeared in a previous run.

## When compensated steps are re-run

A resume re-runs steps that compensation undid **only if the snapshot records them as undone**. That happens when the smith writes a checkpoint *after* compensation completes, which requires one of:

- `smith.EnableCompensationCheckpointing(provider)` (2.3.0), or
- `ForgeWithRecoveryAsync`, which enables it automatically for the supplied provider.

```csharp
var smith = WorkflowForge.CreateSmith();
smith.EnableCompensationCheckpointing(provider);
await smith.ForgeAsync(workflow, foundry);
```

Without post-compensation checkpointing, the last snapshot still marks the undone steps as completed, so the next resume **skips** them — their side effects stay undone and are **not** retried. If your workflow compensates external side effects and you rely on resume to retry them, enable checkpointing.

## Cancellation

From 2.3.0, `OperationCanceledException` from the **caller's** token propagates from recovery and health-check execution instead of being logged as a failure or reported as unhealthy.

## Further reading

- [Persistence extension]({{ "/extensions/#persistence-bring-your-own-storage" | relative_url }}) in the extensions guide
- [Recovery (resume + retry)]({{ "/extensions/#recovery-resume--retry" | relative_url }})
- [Authoring a persistence provider]({{ "/extensions/provider-authoring/" | relative_url }}) — serialization, versioning, and reserved keys
- Package readmes: [WorkflowForge.Extensions.Persistence](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence/README.md), [WorkflowForge.Extensions.Persistence.Recovery](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence.Recovery/README.md)
