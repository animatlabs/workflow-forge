# WorkflowForge.Extensions.Instances

Optional orchestration for **external signals** and **wait** steps. State is as durable as the **`IWorkflowPersistenceProvider`** your app supplies; an in-memory provider is included for tests and single-process demos.

[![NuGet](https://img.shields.io/nuget/v/WorkflowForge.Extensions.Instances.svg)](https://www.nuget.org/packages/WorkflowForge.Extensions.Instances/)

## Install

```bash
dotnet add package WorkflowForge.Extensions.Instances
```

Targets **.NET Standard 2.0**. The package references **WorkflowForge.Extensions.Persistence** (installed transitively).

Design reference: [Instances and signals](https://github.com/animatlabs/workflow-forge/blob/main/docs/architecture/instances-and-signals.md).

## Quick start

```csharp
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Operations;

var registry = new WorkflowRegistry();
registry.Register("OrderApproval", 1, () => WorkflowForge.CreateWorkflow("OrderApproval")
    .AddOperation("Charge", (_, _) => Task.CompletedTask)
    .AddOperation(new WaitForSignalWorkflowOperation("approve"))
    .AddOperation("Ship", (_, _) => Task.CompletedTask)
    .Build());

var runner = new WorkflowInstanceRunner(registry);
var instanceId = await runner.StartAsync("OrderApproval", 1);
// Instance is Waiting — no exception from StartAsync

await runner.SignalAsync(instanceId, "approve", payload: true);
```

## Signal ingress

| Mode | Type | Use case |
|------|------|----------|
| Direct | `DirectWorkflowSignalDelivery` | HTTP handlers call `runner.SignalAsync` |
| Channel | `ChannelWorkflowSignalDelivery` | In-process producers write to `ChannelWriter<WorkflowSignalEnvelope>` |

An envelope with an `InstanceId` resumes exactly that instance. An envelope with an empty `InstanceId` publishes by `SignalName` + `EventKey` to every matching waiter (see below).

Production hosts should pass their own persistence provider:

```csharp
var runner = new WorkflowInstanceRunner(mySqlProvider, registry);
```

Use **`IWorkflowPersistenceConditionalSave`** on the provider when more than one worker may signal the same instance. The provider's stored version (exposed by `GetStoredVersionAsync` on that interface) is the single source of truth for optimistic saves.

**Early signals are rejected, not buffered.** `SignalAsync` throws while an instance is still `Running`; redeliver the signal after the instance reaches `Waiting`. A publish simply skips instances that are not `Waiting` yet.

## Event keys and publish fan-out

A wait can carry an optional **event key** that narrows which published signals wake it:

```csharp
// Wait for ("approve", "order-42") — not just any "approve".
.AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
```

`PublishSignalAsync` delivers to **every** waiter matching the name and key:

```csharp
// Wakes all instances waiting on ("approve", "order-42"); keyless "approve" waiters are untouched.
var delivered = await runner.PublishSignalAsync("approve", "order-42", payload: true);
```

- A publish **without** a key matches only keyless waits; a keyed wait never matches a keyless publish.
- `SignalAsync` stays **instance-addressed**: it ignores the key (the id already identifies the target).
- Each delivery is guarded by the provider's conditional save, so concurrent publishes deliver to an instance **at most once**; the losing publish silently skips it.
- Per-waiter failures are collected and thrown as one `AggregateException` after every waiter was attempted.
- Publish (and the TTL sweep below) require the provider to implement **`IWorkflowInstanceQuery`** (`FindWaitingAsync`); the in-memory provider does. Providers without the capability keep instance-id-addressed `SignalAsync`.

## Instance lifecycle events

The runner raises additive observer events with transition payloads: `Started`, `Waiting`, `SignalReceived`, `Resumed`, `Completed`, and `Failed` (carrying the exception):

```csharp
runner.Waiting += (_, e) => Console.WriteLine($"{e.InstanceId} waits for '{e.SignalName}' key='{e.EventKey}'");
runner.Failed += (_, e) => Console.WriteLine($"{e.InstanceId} failed: {e.Exception?.Message}");
```

Handlers are **observers**: each invocation is isolated, so a throwing handler cannot fail the run or block the remaining handlers. These events are in-process notifications only — they do not deliver or persist signals.

## Wait timeouts

A wait can carry a deadline:

```csharp
.AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42", waitTimeout: TimeSpan.FromHours(24)))
```

The runner runs no timer. Hosts call the explicit sweep on a schedule:

```csharp
var expired = await runner.ExpireTimedOutWaitsAsync(); // fails elapsed waits, returns their ids
```

Expired instances end `Failed` (their record keeps the expected signal and key); the `Failed` event carries a `TimeoutException`. Waits without a timeout are never expired.