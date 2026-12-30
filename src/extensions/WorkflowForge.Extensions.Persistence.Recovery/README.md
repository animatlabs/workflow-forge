# WorkflowForge.Extensions.Persistence.Recovery

After a failure or restart, pick up persisted checkpoints again: `RecoveryCoordinator` loads state, restores foundry properties, and retries with configurable backoff.

[![NuGet](https://img.shields.io/nuget/v/WorkflowForge.Extensions.Persistence.Recovery.svg)](https://www.nuget.org/packages/WorkflowForge.Extensions.Persistence.Recovery/)

## Install

```bash
dotnet add package WorkflowForge.Extensions.Persistence.Recovery
```

Targets .NET Standard 2.0 or later. You need a shared `IWorkflowPersistenceProvider` with the main persistence middleware.

Recovery is **at-least-once** for side effects (including operations re-run after compensation). See [At-least-once execution and recovery](https://github.com/animatlabs/workflow-forge/blob/main/docs/core/at-least-once-execution.md).

## Quick Start

```csharp
using WorkflowForge;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Recovery;
using WorkflowForge.Extensions.Persistence.Recovery.Options;

// Your IWorkflowPersistenceProvider implementation (shared with runtime persistence middleware)
IWorkflowPersistenceProvider provider = /* your provider */;

var coordinator = new RecoveryCoordinator(provider, logger, new RecoveryMiddlewareOptions
{
    MaxRetryAttempts = 3,
    BaseDelay = TimeSpan.FromSeconds(1),
    UseExponentialBackoff = true
});

await coordinator.ResumeAsync(
    // The factory MUST attach PersistenceMiddleware with the same provider - see below.
    foundryFactory: () =>
    {
        var foundry = WorkflowForge.CreateFoundry("OrderService");
        foundry.UsePersistence(provider, persistenceOptions);
        return foundry;
    },
    workflowFactory: BuildProcessOrderWorkflow,
    foundryKey: stableFoundryKey,
    workflowKey: stableWorkflowKey);
```

> **The foundry factory must attach `PersistenceMiddleware`.** Resume always replays the workflow
> from operation index 0; it is that middleware, reading the same snapshot, that short-circuits the
> operations already completed. Without it every completed operation re-executes, repeating side
> effects such as a payment capture.

## Key points

- Replays from index 0; `PersistenceMiddleware` short-circuits operations below the saved `NextOperationIndex`.
- `MaxRetryAttempts` bounds total execution attempts (the initial attempt plus retries), with exponential or fixed backoff.
- `IRecoveryCatalog` supports batch resume over many pending executions.
- Depends on WorkflowForge core and the persistence contracts only.

## Configuration

### Via appsettings.json

```json
{
  "WorkflowForge": {
    "Extensions": {
      "Recovery": {
        "Enabled": true,
        "MaxRetryAttempts": 3,
        "BaseDelay": "00:00:01",
        "UseExponentialBackoff": true,
        "AttemptResume": true
      }
    }
  }
}
```

### Via code

```csharp
using WorkflowForge;
using WorkflowForge.Extensions.Persistence.Recovery.Options;

var smith = WorkflowForge.CreateSmith();
var options = new RecoveryMiddlewareOptions
{
    Enabled = true,
    MaxRetryAttempts = 3,
    BaseDelay = TimeSpan.FromSeconds(1),
    UseExponentialBackoff = true,
    AttemptResume = true
};

await smith.ForgeWithRecoveryAsync(
    workflow,
    foundry,
    provider,
    foundryKey,
    workflowKey,
    options);
```

### Via dependency injection

```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WorkflowForge.Extensions.Persistence.Recovery;

services.AddRecoveryConfiguration(configuration);
var options = serviceProvider.GetRequiredService<IOptions<RecoveryMiddlewareOptions>>().Value;
```

[Recovery configuration](https://animatlabs.com/workflow-forge/core/configuration/)

## Usage patterns

### Single workflow recovery

```csharp
// Resume from last checkpoint. The factory attaches PersistenceMiddleware so completed
// operations are short-circuited instead of re-executed.
await coordinator.ResumeAsync(
    foundryFactory: () =>
    {
        var foundry = WorkflowForge.CreateFoundry("OrderService");
        foundry.UsePersistence(provider, persistenceOptions);
        return foundry;
    },
    workflowFactory: BuildProcessOrderWorkflow,
    foundryKey: stableFoundryKey,
    workflowKey: stableWorkflowKey);
```

### Batch recovery

```csharp
using WorkflowForge.Extensions.Persistence.Abstractions;

public class MyCatalog : IRecoveryCatalog
{
    private readonly IWorkflowPersistenceProvider _provider;

    public MyCatalog(IWorkflowPersistenceProvider provider)
    {
        _provider = provider;
    }

    public async Task<IReadOnlyList<WorkflowExecutionSnapshot>> ListPendingAsync(
        CancellationToken cancellationToken = default)
    {
        // Query your storage for pending workflows and return snapshots with FoundryExecutionId and WorkflowId
        return Array.Empty<WorkflowExecutionSnapshot>();
    }
}

var catalog = new MyCatalog(provider);
int resumedCount = await coordinator.ResumeAllAsync(
    foundryFactory: () =>
    {
        var foundry = WorkflowForge.CreateFoundry("BatchRecovery");
        foundry.UsePersistence(provider, persistenceOptions);
        return foundry;
    },
    workflowFactory: BuildWorkflow,
    catalog: catalog);
```

`ResumeAllAsync` continues past a snapshot it cannot resume and logs the failure, which is why the
coordinator requires a logger.

## Stable keys and invariants

### Stable keys

**Critical**: Use stable, deterministic keys for foundry and workflow:

```csharp
// Good: Stable keys
var foundryKey = Guid.Parse("a1b2c3d4-e5f6-7890-abcd-ef1234567890");
var workflowKey = Guid.Parse("b2c3d4e5-f6a7-8901-bcde-f12345678901");

// Bad: Random keys (won't find saved state)
var foundryKey = Guid.NewGuid();  // Different every time!
```

### Operation order

Keep workflow operation order stable across versions:

```text
// Pseudocode illustrating operation ordering rules:

// Version 1
workflow: [ValidateOrder] → [ChargePayment]

// Version 2 - OK: Append new operations at the end
workflow: [ValidateOrder] → [ChargePayment] → [SendNotification]

// Version 2 - BAD: Reorder existing operations
workflow: [ChargePayment] → [ValidateOrder]  // Recovery will break!
```

### State restoration

Ensure necessary state is in `foundry.Properties`:

```csharp
// Good: Store state in properties
foundry.SetProperty("OrderId", orderId);
foundry.SetProperty("CustomerId", customerId);
foundry.SetProperty("PaymentId", paymentId);

// Operations can access this state after recovery
var orderId = foundry.GetPropertyOrDefault<string>("OrderId");
```

## Recovery flow

1. **Load Snapshot**: read state from the provider
2. **Restore Properties**: `PersistenceMiddleware` copies saved keys into the foundry
3. **Short-circuit Completed**: the workflow replays from index 0; `PersistenceMiddleware` returns the
   cached output for every operation below `NextOperationIndex` instead of running it
4. **Resume Execution**: remaining operations run for real
5. **Retry on Failure**: `RecoveryMiddlewareOptions` controls backoff and attempts

## Error handling

```csharp
try
{
    await coordinator.ResumeAsync(...);
}
catch (Exception ex)
{
    logger.LogError(ex, "Failed to resume workflow after exhausting retries");
    // Handle permanent failure
}
```

## Links

- [Getting Started](https://animatlabs.com/workflow-forge/getting-started/getting-started/)
- [Configuration Guide](https://animatlabs.com/workflow-forge/core/configuration/)
- [Extensions Overview](https://animatlabs.com/workflow-forge/extensions/)
- [Persistence Extension](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Persistence/README.md)
- [Sample 21: Recovery](https://github.com/animatlabs/workflow-forge/blob/main/src/samples/WorkflowForge.Samples.BasicConsole/README.md)
