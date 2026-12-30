---
title: Samples Catalog
description: 42 progressive samples covering basic workflows, compensation, parallel execution, Instances signals, and real-world patterns in WorkflowForge.
---

# WorkflowForge Samples Catalog

**Total Samples**: 42  
**Project**: `src/samples/WorkflowForge.Samples.BasicConsole`

> Samples use **`WorkflowOperationBase`** for custom steps unless noted.

## Table of Contents

- [Learning Path](#learning-path)
- [Category 1: Basic (Samples 1-4)](#category-1-basic-samples-1-4)
- [Category 2: Control Flow (Samples 5-8)](#category-2-control-flow-samples-5-8)
- [Category 3: Configuration & Middleware (Samples 9-12)](#category-3-configuration--middleware-samples-9-12)
- [Category 4: Extensions (Samples 13-18, 21-25)](#category-4-extensions-samples-13-18-21-25)
- [Category 5: Advanced (Samples 19-20)](#category-5-advanced-samples-19-20)
- [Category 6: Onboarding & Guidelines (Samples 26-42)](#category-6-onboarding--guidelines-samples-26-42)
- [Key Patterns Across All Samples](#key-patterns-across-all-samples)
- [Sample Execution Order (Recommended)](#sample-execution-order-recommended)
- [Sample Coverage Matrix](#sample-coverage-matrix)

---

## Learning Path

**Beginner** → Samples 1-4  
**Intermediate** → Samples 5-12  
**Advanced** → Samples 13-37

---

## Category 1: Basic (Samples 1-4)

### Samples 1–2: `HelloWorldSample.cs`, `DataPassingSample.cs`

- **1**: Minimal `CreateWorkflow`, one class-based op (`GreetingOperation`), `CreateFoundry`, `CreateSmith`, `ForgeAsync`.
- **2**: `SetProperty` / `GetPropertyOrDefault` between steps.

```csharp
var workflow = WorkflowForge.CreateWorkflow()
    .WithName("HelloWorldWorkflow")
    .AddOperation(new GreetingOperation("Hello from WorkflowForge!"))
    .Build();

using var foundry = WorkflowForge.CreateFoundry("HelloWorldWorkflow");
using var smith = WorkflowForge.CreateSmith();
await smith.ForgeAsync(workflow, foundry);
```

```csharp
foundry.SetProperty("Input", inputData);

// Operation 1
foundry.SetProperty("ProcessedData", result);

// Operation 2
var data = foundry.GetPropertyOrDefault<DataType>("ProcessedData");
```

---

### Sample 3: MultipleOutcomesSample.cs

Reads flags like `IsApproved` from the foundry and branches.

```csharp
var approved = foundry.GetPropertyOrDefault<bool>("IsApproved");
if (approved) {
    // Happy path
} else {
    // Alternative path
}
```

---

### Sample 4: ClassBasedOperationsSample.cs

`WorkflowOperationBase` subclasses, output chaining, and shared properties. Use this when a step outgrows a lambda.

**Key Code Pattern**:
```csharp
public sealed class ValidateOrderOperation : WorkflowOperationBase
{
    public override string Name => "ValidateOrder";

    protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken ct)
    {
        var userName = foundry.Properties["user_name"]?.ToString();
        var orderTotal = (decimal)foundry.Properties["order_total"]!;
        
        foundry.SetProperty("order_valid", orderTotal > 0 && !string.IsNullOrEmpty(userName));
        return Task.FromResult(inputData);
    }
}

// Usage
foundry
    .WithOperation(new ValidateOrderOperation())
    .WithOperation(new CalculateShippingOperation())
    .WithOperation(new ProcessPaymentOperation());
```

Prefer `WorkflowOperationBase` once the step needs structure or tests.

---

## Category 2: Control Flow (Samples 5-8)

### Sample 5: ConditionalWorkflowSample.cs

`ConditionalWorkflowOperation`: predicate picks the true or false child op.

```csharp
var conditional = new ConditionalWorkflowOperation(
    condition: (input, foundry) => foundry.GetPropertyOrDefault<bool>("Condition"),
    trueOperation: new TrueOperation(),
    falseOperation: new FalseOperation(),
    name: "CheckCondition"
);
```

---

### Sample 6: ForEachLoopSample.cs

`ForEachWorkflowOperation`: shared input, split collection, or no input, with optional concurrency cap.

**Snippet**:
```csharp
// Shared input - all operations receive the same input data
var sharedInput = ForEachWorkflowOperation.CreateSharedInput(
    new[] { op1, op2, op3 },
    maxConcurrency: 4,
    name: "ProcessAllItems"
);

// Split input - input collection is distributed among operations
var splitInput = ForEachWorkflowOperation.CreateSplitInput(
    new[] { op1, op2, op3 },
    maxConcurrency: 2
);

// No input - operations receive null input
var noInput = ForEachWorkflowOperation.CreateNoInput(operations);
```

---

### Sample 7: ErrorHandlingSample.cs

Try/catch in `ForgeAsyncCore`, `RestoreAsync` undo, smith/foundry failure events.

**Snippet**:
```csharp
protected override async Task<object?> ForgeAsyncCore(...) {
    try {
        // Operation logic
    } catch (Exception ex) {
        // Handle error
        throw;
    }
}

public override async Task RestoreAsync(...) {
    // Compensate/rollback
}
```

---

### Sample 8: BuiltInOperationsSample.cs

One workflow touches `LoggingOperation`, `DelayOperation`, `DelegateWorkflowOperation`, `ActionWorkflowOperation`, and a custom `WorkflowOperationBase`-derived `CustomTimedOperation`. (Conditional and loop composition live in Samples 5-6, not here.)

**Snippet**:
```csharp
foundry.AddOperation(LoggingOperation.Info("Starting delay operations demonstration"));
foundry.AddOperation(DelayOperation.FromSeconds(1));
foundry.AddOperation(new CustomTimedOperation("Custom operation with timing", TimeSpan.FromMilliseconds(300)));
foundry.AddOperation(new DelegateWorkflowOperation("CounterIncrement", (input, foundry, token) => { ... }));
foundry.AddOperation(new ActionWorkflowOperation("ActionOperation", async (input, foundry, token) => { ... }));
```

---

## Category 3: Configuration & Middleware (Samples 9-12)

### Sample 9: OptionsPatternSample.cs

Bind `WorkflowForgeOptions` from configuration; read via `IOptions<WorkflowForgeOptions>`.

```csharp
services.Configure<WorkflowForgeOptions>(
    Configuration.GetSection(WorkflowForgeOptions.DefaultSectionName)
);

var config = serviceProvider.GetRequiredService<IOptions<WorkflowForgeOptions>>();
```

---

### Sample 10: ConfigurationProfilesSample.cs

Six configuration profiles for different environments: Minimal (zero setup), Development (verbose logging), Production (correlation IDs, audit-style output), High Performance (minimal logging and delays), Options pattern (bound from `appsettings.json`), and Custom (tailored features).

```csharp
// Minimal: just create a foundry with defaults
using var foundry = WorkflowForge.CreateFoundry("MinimalConfig");

// Options pattern: bind WorkflowForgeOptions from appsettings.json
services.Configure<WorkflowForgeOptions>(
    configuration.GetSection(WorkflowForgeOptions.DefaultSectionName));
var settings = serviceProvider
    .GetRequiredService<IOptions<WorkflowForgeOptions>>().Value;

using var optionsFoundry = WorkflowForge.CreateFoundry("OptionsPatternConfig");
optionsFoundry.Properties["max_concurrent"] = settings.MaxConcurrentWorkflows;
```

---

### Sample 11: WorkflowEventsSample.cs

Subscribe on the smith for workflow/compensation hooks; on the foundry for per-op hooks.

```csharp
smith.WorkflowStarted += (sender, args) => { ... };
smith.WorkflowCompleted += (sender, args) => { ... };
smith.WorkflowFailed += (sender, args) => { ... };

foundry.OperationStarted += (sender, args) => { ... };
foundry.OperationCompleted += (sender, args) => { ... };
foundry.OperationFailed += (sender, args) => { ... };

smith.CompensationTriggered += (sender, args) => { ... };
smith.CompensationCompleted += (sender, args) => { ... };
```

---

### Sample 12: MiddlewareSample.cs

Custom `IWorkflowOperationMiddleware`: ordered wrappers (timing, logging, checks).

**Snippet**:
```csharp
public class TimingMiddleware : IWorkflowOperationMiddleware
{
    public async Task<object?> ExecuteAsync(
        IWorkflowOperation operation,
        IWorkflowFoundry foundry,
        object? inputData,
        Func<CancellationToken, Task<object?>> next,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        try {
            return await next(cancellationToken);
        } finally {
            sw.Stop();
            foundry.SetProperty($"{operation.Name}.ExecutionTime", sw.ElapsedMilliseconds);
        }
    }
}

foundry.AddMiddleware(new TimingMiddleware());
```

---

## Category 4: Extensions (Samples 13-18, 21-25)

### Sample 13: SerilogIntegrationSample.cs

`SerilogLoggerFactory` produces `IWorkflowForgeLogger` for `CreateSmith` or your foundry path.

```csharp
using WorkflowForge.Extensions.Logging.Serilog;

var logger = SerilogLoggerFactory.CreateLogger(new SerilogLoggerOptions
{
    MinimumLevel = "Information",
    EnableConsoleSink = true
});
var smith = WorkflowForge.CreateSmith(logger);
```

**Extension**: WorkflowForge.Extensions.Logging.Serilog  
**Bundling**: ILRepack internalizes Serilog.

---

### Sample 14: PollyResilienceSample.cs

Polly resilience via `UsePollyFromSettings` and `PollyMiddlewareOptions` (development, production, and enterprise scenarios).

```csharp
foundry.UsePollyFromSettings(new PollyMiddlewareOptions
{
    Retry = { MaxRetryAttempts = 5 },
    CircuitBreaker = { IsEnabled = true },
    Timeout = { IsEnabled = true },
    EnableComprehensivePolicies = true
});
```

**Extension**: WorkflowForge.Extensions.Resilience.Polly  
**Bundling**: ILRepack internalizes Polly.

---

### Sample 15: OpenTelemetryObservabilitySample.cs

`EnableOpenTelemetry` on the foundry; exporters live in your host setup.

```csharp
using WorkflowForge.Extensions.Observability.OpenTelemetry;

var foundry = WorkflowForge.CreateFoundry("ProcessOrder");
foundry.EnableOpenTelemetry(new WorkflowForgeOpenTelemetryOptions
{
    ServiceName = "OrderService",
    ServiceVersion = "1.0.0"
});
```

**Extension**: WorkflowForge.Extensions.Observability.OpenTelemetry  
**Bundling**: none. The extension depends only on `System.Diagnostics.DiagnosticSource`; you own the OpenTelemetry SDK.

---

### Sample 16: HealthChecksSample.cs

`CreateHealthCheckService` / `CheckFoundryHealthAsync` for probe-style checks (wire ASP.NET in your app).

```csharp
var healthService = foundry.CreateHealthCheckService();
var overallStatus = await foundry.CheckFoundryHealthAsync(healthService);
```

**Extension**: WorkflowForge.Extensions.Observability.HealthChecks  
**Dependencies**: Uses Microsoft/System types alongside the extension; no ILRepack merge for those.

---

### Sample 17: PerformanceMonitoringSample.cs

`EnablePerformanceMonitoring` plus `GetPerformanceStatistics()` (duration and allocation counters).

```csharp
foundry.EnablePerformanceMonitoring();

var stats = foundry.GetPerformanceStatistics();
Console.WriteLine($"Total Duration: {stats.TotalDuration}ms");
Console.WriteLine($"Memory Allocated: {stats.TotalMemoryAllocated} bytes");
```

**Extension**: WorkflowForge.Extensions.Observability.Performance (no extra third-party packages).

---

### Sample 18: PersistenceSample.cs

`UsePersistence` with a provider. The sample uses `FilePersistenceProvider` from `WorkflowForge.Samples.BasicConsole` only (not shipped on NuGet); checkpoints follow your options.

```csharp
var persistenceProvider = new FilePersistenceProvider("./state");
foundry.UsePersistence(persistenceProvider);

// Workflow state automatically checkpointed
```

**Extension**: WorkflowForge.Extensions.Persistence (bring-your-own storage).

---

### Sample 21: RecoveryOnlySample.cs

`ForgeWithRecoveryAsync` with the same provider/keys you used when saving state.

```csharp
var provider = new MyPersistenceProvider();
using var foundry = WorkflowForge.CreateFoundry("RecoveredWorkflow");
foundry.UsePersistence(provider, options);

// Resume workflow from last checkpoint
await smith.ForgeWithRecoveryAsync(
    workflow, foundry, provider,
    foundryKey, workflowKey);
```

**Extension**: WorkflowForge.Extensions.Persistence.Recovery.

---

### Sample 22: ResilienceRecoverySample.cs

The base Resilience package's `RetryMiddleware` retries transient failures; recovery replays after restart.

```csharp
// Add base Resilience retry middleware to foundry
var retry = RetryMiddleware.WithExponentialBackoff(
    foundry.Logger,
    initialDelay: TimeSpan.FromMilliseconds(25),
    maxDelay: TimeSpan.FromMilliseconds(75),
    maxAttempts: 2);
foundry.AddMiddleware(retry);

// Execute with recovery support
await smith.ForgeWithRecoveryAsync(
    workflow, foundry, persistenceProvider,
    foundryKey, workflowKey,
    new RecoveryMiddlewareOptions { MaxRetryAttempts = 3, ... });

// Workflow benefits from both retry and recovery
```

**Extensions**: Resilience (base) and Persistence.Recovery together.

---

### Sample 23: ValidationSample.cs

`UseValidation` runs DataAnnotations on a model pulled from the foundry (here `Order`).

```csharp
using System.ComponentModel.DataAnnotations;

public class Order
{
    [Required]
    public string CustomerId { get; set; } = string.Empty;

    [Range(0.01, double.MaxValue)]
    public decimal Amount { get; set; }
}

foundry.UseValidation(
    f => f.GetPropertyOrDefault<Order>("Order"));
```

**Extension**: WorkflowForge.Extensions.Validation (DataAnnotations only).

---

### Sample 24: AuditSample.cs

`UseAudit` with `InMemoryAuditProvider` in the sample; plug your own `IAuditProvider` for storage.

```csharp
var auditProvider = new InMemoryAuditProvider();
foundry.UseAudit(
    auditProvider,
    options: new AuditMiddlewareOptions { DetailLevel = AuditDetailLevel.Standard },
    initiatedBy: "user@example.com");

// All operations automatically audited
var entries = auditProvider.Entries;
```

**Extension**: WorkflowForge.Extensions.Audit (no extra third-party packages).

---

### Sample 25: ConfigurationSample.cs

Registers audit, validation, persistence, recovery, and Polly from `appsettings.json`, then calls each `Use*` only when options say enabled.

```csharp
// Setup DI with configuration
var services = new ServiceCollection();
var configuration = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json")
    .Build();

// Register extension configurations
services.AddAuditConfiguration(configuration);
services.AddValidationConfiguration(configuration);
services.AddPersistenceConfiguration(configuration);
services.AddRecoveryConfiguration(configuration);
services.AddWorkflowForgePolly(configuration);

// Check if extension is enabled before use
var auditOptions = serviceProvider.GetRequiredService<IOptions<AuditMiddlewareOptions>>();
if (auditOptions.Value.Enabled)
{
    foundry.UseAudit(auditProvider, auditOptions.Value);
}
```

Options toggles plus the usual registration helpers.

---

## Category 5: Advanced (Samples 19-20)

### Sample 19: ComprehensiveIntegrationSample.cs

Serilog logging, Polly resilience (`UsePollyFromSettings`), and OpenTelemetry (`EnableOpenTelemetry`) in an e-commerce order flow.

```csharp
using var foundry = WorkflowForge.CreateFoundry("ECommerceOrderProcessing", logger);

foundry.UsePollyFromSettings(new PollyMiddlewareOptions
{
    Retry = { MaxRetryAttempts = 5 },
    CircuitBreaker = { IsEnabled = true }
});

foundry.EnableOpenTelemetry(new WorkflowForgeOpenTelemetryOptions
{
    ServiceName = "ECommerceOrderService",
    ServiceVersion = "1.0.0"
});
```

**Extensions**: Logging.Serilog, Resilience.Polly, Observability.OpenTelemetry (as wired in the sample).

---

### Sample 20: OperationCreationPatternsSample.cs

Shows `WorkflowOperationBase`, inline async/sync ops, and `WorkflowOperationBase<TInput, TOutput>`.

```csharp
// Class-based (production-recommended) - extend WorkflowOperationBase
public class ProcessOrderOperation : WorkflowOperationBase
{
    protected override async Task<object?> ForgeAsyncCore(...) { ... }
}

// Inline async
.AddOperation("Process", async (foundry, ct) => { ... })

// Inline sync
.AddOperation("Process", (foundry) => { ... })

// Typed generic - extend WorkflowOperationBase<TInput, TOutput>
public class ProcessOperation : WorkflowOperationBase<Order, OrderResult>
{
    protected override async Task<OrderResult> ForgeAsyncCore(Order input, ...) { ... }
}
```

Classes when you need DI or tests; lambdas for glue.

---

## Category 6: Onboarding & Guidelines (Samples 26-42)

### Sample 26: DependencyInjectionSample.cs

`AddWorkflowForge` / `AddWorkflowSmith`, resolve `IWorkflowSmith`, resolve app services inside ops.

```csharp
var services = new ServiceCollection();
services.AddSingleton<IConfiguration>(configuration);
services.AddSingleton<IWorkflowForgeLogger>(_ => new ConsoleLogger("WF-DI"));

services.AddWorkflowForge(configuration);
services.AddWorkflowSmith();

services.AddSingleton<IOrderIdGenerator, OrderIdGenerator>();

using var provider = services.BuildServiceProvider();
var smith = provider.GetRequiredService<IWorkflowSmith>();

var workflow = WorkflowForge.CreateWorkflow("DiConfiguredWorkflow")
    .AddOperation(new GenerateOrderIdOperation())
    .Build();

await smith.ForgeAsync(workflow);
```

**Extension**: WorkflowForge.Extensions.DependencyInjection.

---

### Sample 27: WorkflowMiddlewareSample.cs

`IWorkflowMiddleware` wraps the whole workflow on the smith; operation middleware lives on the foundry.

```csharp
public sealed class WorkflowTimingMiddleware : IWorkflowMiddleware
{
    public async Task ExecuteAsync(
        IWorkflow workflow, 
        IWorkflowFoundry foundry, 
        Func<Task> next, 
        CancellationToken cancellationToken)
    {
        var start = DateTimeOffset.UtcNow;
        foundry.Logger.LogInformation("[WorkflowTiming] Starting {WorkflowName}", workflow.Name);
        
        await next().ConfigureAwait(false);
        
        var duration = DateTimeOffset.UtcNow - start;
        foundry.Logger.LogInformation("[WorkflowTiming] Completed in {DurationMs}ms", duration.TotalMilliseconds.ToString("F0"));
    }
}

var smith = WorkflowForge.CreateSmith(logger);
smith.AddWorkflowMiddleware(new WorkflowTimingMiddleware());
smith.AddWorkflowMiddleware(new WorkflowAuditMiddleware());

await smith.ForgeAsync(workflow);
```

---

### Sample 28: CancellationAndTimeoutSample.cs

`OperationTimeoutMiddleware` vs cancelling `ForgeAsync`; handles `TimeoutException` and `OperationCanceledException`.

```csharp
// Timeout via middleware
using var foundry = WorkflowForge.CreateFoundry("TimeoutDemo");
foundry.AddMiddleware(new OperationTimeoutMiddleware(TimeSpan.FromMilliseconds(100), foundry.Logger));
foundry.WithOperation(new SlowOperation("SlowOp", 300));

try
{
    await foundry.ForgeAsync();
}
catch (TimeoutException ex)
{
    Console.WriteLine($"Timeout triggered: {ex.Message}");
}

// Cancellation via token
using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
try
{
    await foundry.ForgeAsync(cts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("Operation cancelled.");
}
```

---

### Sample 29: ContinueOnErrorSample.cs

`ContinueOnError = true` keeps the list going, then one `AggregateException` at the end.

```csharp
var options = new WorkflowForgeOptions { ContinueOnError = true };
using var foundry = WorkflowForge.CreateFoundry("ContinueOnErrorDemo", options: options);

foundry
    .WithOperation(new SuccessOperation("First"))
    .WithOperation(new FailingOperation("FailurePoint"))
    .WithOperation(new SuccessOperation("Final"));

try
{
    await foundry.ForgeAsync();
}
catch (AggregateException ex)
{
    Console.WriteLine($"AggregateException with {ex.InnerExceptions.Count} error(s).");
}

// Final operation still executed despite earlier failure
Console.WriteLine($"Final operation ran: {foundry.GetPropertyOrDefault<bool>("final.ran", false)}");
```

---

### Sample 30: CompensationBehaviorSample.cs

`FailFastCompensation` and `ThrowOnCompensationError` change how restore failures propagate.

```csharp
var options = new WorkflowForgeOptions
{
    FailFastCompensation = true,
    ThrowOnCompensationError = true
};

using var foundry = WorkflowForge.CreateFoundry("CompensationDemo", options: options);

var workflow = WorkflowForge.CreateWorkflow("CompensationWorkflow")
    .AddOperation(new CompensatableOperation("StepA"))
    .AddOperation(new CompensatableOperation("StepB"))
    .AddOperation(new FailingOperation("FailurePoint"))
    .Build();

try
{
    await smith.ForgeAsync(workflow, foundry);
}
catch (AggregateException ex)
{
    Console.WriteLine($"Compensation errors: {ex.InnerExceptions.Count}");
}
```

---

### Sample 31: FoundryReuseSample.cs

One foundry from `smith.CreateFoundry()`, multiple `ForgeAsync` calls; properties accumulate.

```csharp
var smith = WorkflowForge.CreateSmith();
using var foundry = smith.CreateFoundry();

var workflowA = WorkflowForge.CreateWorkflow("ReuseA")
    .AddOperation(new RecordRunOperation("FirstWorkflow"))
    .Build();

var workflowB = WorkflowForge.CreateWorkflow("ReuseB")
    .AddOperation(new RecordRunOperation("SecondWorkflow"))
    .Build();

await smith.ForgeAsync(workflowA, foundry);
await smith.ForgeAsync(workflowB, foundry);

// Properties persist across workflow executions
var runs = foundry.GetPropertyOrDefault<List<string>>("runs") ?? new();
Console.WriteLine($"Runs: {string.Join(", ", runs)}"); // Output: FirstWorkflow, SecondWorkflow
```

---

### Sample 32: OutputChainingSample.cs

Each op's return becomes the next op's `inputData` unless `EnableOutputChaining` is false.

```csharp
using var foundry = WorkflowForge.CreateFoundry("OutputChainingDemo");

foundry
    .WithOperation(new SeedNumberOperation())      // Returns: 7
    .WithOperation(new MultiplyOperation(3))       // Receives: 7, Returns: 21
    .WithOperation(new FormatResultOperation());   // Receives: 21, Returns: "Result: 21"

await foundry.ForgeAsync();

// Each operation receives the previous operation's output as inputData (extend WorkflowOperationBase)
protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken ct)
{
    var value = inputData is int number ? number : 0;
    var result = value * _multiplier;
    Console.WriteLine($"Multiplied {value} by {_multiplier} = {result}");
    return Task.FromResult<object?>(result);
}
```

---

### Sample 33: ServiceProviderResolutionSample.cs

Pass one `IServiceProvider` to `CreateSmith`; resolve from `foundry.ServiceProvider` in `ForgeAsyncCore`.

```csharp
var services = new ServiceCollection();
services.AddSingleton<IWorkflowForgeLogger>(_ => new ConsoleLogger("WF-Services"));
services.AddSingleton<IPriceCalculator, PriceCalculator>();
using var provider = services.BuildServiceProvider();

var smith = WorkflowForge.CreateSmith(
    provider.GetRequiredService<IWorkflowForgeLogger>(), 
    provider);

var workflow = WorkflowForge.CreateWorkflow("ServiceProviderDemo")
    .AddOperation(new CalculateTotalOperation())
    .Build();

await smith.ForgeAsync(workflow);

// Inside the operation (extend WorkflowOperationBase)
protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken ct)
{
    var calculator = foundry.ServiceProvider?.GetRequiredService<IPriceCalculator>()
        ?? throw new InvalidOperationException("IPriceCalculator not registered.");
    
    var total = calculator.CalculateTotal(subtotal: 120m, taxRate: 0.08m);
    return Task.FromResult<object?>(total);
}
```

---

### Sample 34: WorkflowTimeoutSample.cs

Bounds the total run time of a workflow, as opposed to a single operation. Register
`WorkflowTimeoutMiddleware` on the smith, not the foundry.

```csharp
using var foundry = WorkflowForge.CreateFoundry("WorkflowTimeoutDemo");
using var smith = WorkflowForge.CreateSmith();

smith.AddWorkflowMiddleware(new WorkflowTimeoutMiddleware(TimeSpan.FromMilliseconds(250), foundry.Logger));

var workflow = WorkflowForge.CreateWorkflow("SlowPipeline")
    .AddOperation("Step1", async (_, ct) => await Task.Delay(200, ct))
    .AddOperation("Step2", async (_, ct) => await Task.Delay(200, ct))
    .Build();

await smith.ForgeAsync(workflow, foundry);   // throws once the budget is spent
```

---

### Sample 35: OpenTelemetryAutoInstrumentationSample.cs

`EnableOpenTelemetry` registers middleware that emits one span per operation. Your application owns
the OpenTelemetry SDK and subscribes with `AddSource(serviceName)` / `AddMeter(serviceName)`.

```csharp
using var foundry = WorkflowForge.CreateFoundry("OrderPipeline");

foundry.EnableOpenTelemetry(new WorkflowForgeOpenTelemetryOptions
{
    ServiceName = "MyApp.Orders",
    EnableTracing = true,
    EnableMetrics = true,
    EnableSystemMetrics = false
});

using var smith = WorkflowForge.CreateSmith();

// Parents the per-operation spans under one workflow span.
var workflowMiddleware = foundry.CreateOpenTelemetryWorkflowMiddleware();
if (workflowMiddleware != null)
{
    smith.AddWorkflowMiddleware(workflowMiddleware);
}

await smith.ForgeAsync(workflow, foundry);   // no StartActivity calls needed in operations
```

---

### Sample 36: AuditDetailLevelsSample.cs

Runs the same workflow at every `AuditDetailLevel` and prints what each one captures.

```csharp
var provider = new InMemoryAuditProvider();

using var foundry = WorkflowForge.CreateFoundry("AuditDetailLevels");
foundry.AddMiddleware(new AuditMiddleware(
    provider,
    new AuditMiddlewareOptions { DetailLevel = AuditDetailLevel.Verbose },
    initiatedBy: "sample-user"));

await foundry.ForgeAsync();

var entry = provider.Entries.Last(e => e.EventType == AuditEventType.OperationCompleted);
Console.WriteLine(string.Join(", ", entry.Metadata.Keys));
```

| Level | Adds |
|-------|------|
| `Minimal` | Event type, timestamp, workflow/operation name. No metadata, duration or initiator. |
| `Standard` | Execution IDs, status, duration, audit timestamp, user context. |
| `Verbose` | Every foundry property in the entry metadata. |
| `Complete` | Operation input and output payloads, regardless of `LogDataPayloads`. |

---

### Sample 37: PersistenceTriggersSample.cs

Shows when each `PersistOn*` option writes a checkpoint, by counting the saves a recording provider
receives.

```csharp
foundry.UsePersistence(provider, new PersistenceOptions
{
    InstanceId = "orders-instance",
    WorkflowKey = "OrderPipeline",
    PersistOnOperationComplete = true,   // checkpoint after each non-final operation
    PersistOnWorkflowComplete = true,    // checkpoint after the final operation
    PersistOnFailure = true              // checkpoint the failed operation so a resume re-runs it
});
```

---

### Sample 38: InstanceSignalSample.cs

**Extension**: `WorkflowForge.Extensions.Instances`.

Start a workflow, pause on `WaitForSignalWorkflowOperation("approve")`, then call `SignalAsync` to finish. A pause is control flow, not a failure, so compensation does not run. In-memory state is lost when the process exits.

```csharp
var runner = new WorkflowInstanceRunner(registry);
var id = await runner.StartAsync("ApproveShip", 1);
await runner.SignalAsync(id, "approve", payload: "manager-ok");
```

---

### Sample 39: InstanceRestartSample.cs

**Extension**: `WorkflowForge.Extensions.Instances` + `WorkflowForge.Extensions.Persistence.Sqlite`.

Durable restart through the SQLite persistence package: the snapshot lives in a real database file, and a brand-new provider and runner over that file resume the instance — the same thing that would happen after a process exit. Typed input (an `int`) survives the JSON round-trip through the database.

```csharp
var provider1 = SqliteWorkflowPersistenceProvider.CreateFileBacked(dbPath);
var runner1 = new WorkflowInstanceRunner(provider1, registry);
var id = await runner1.StartAsync("RestartDemo", 1, input: 42);

// Simulated restart: nothing shared with the first runner except the file.
var provider2 = SqliteWorkflowPersistenceProvider.CreateFileBacked(dbPath);
var runner2 = new WorkflowInstanceRunner(provider2, registry);
await runner2.SignalAsync(id, "continue", 1);
```

---

### Sample 40: InstanceSqliteConcurrentSample.cs

**Extension**: `WorkflowForge.Extensions.Instances` + `WorkflowForge.Extensions.Persistence.Sqlite`.

Uses the package's `SqliteWorkflowPersistenceProvider` (optimistic concurrency via `TrySaveIfVersionAsync`). The workflow waits on `approve` first; two parallel `approve` signals then race and exactly one wins. Each persistence operation opens its own connection, so the race is resolved by the database's conditional update — the same outcome two separate processes would get. The winner's resume runs `Charge` once, then `Ship`, so the sample's `chargeCount` assertion actually guards the winning resume.

---

### Sample 41: InstanceEventKeyFanoutSample.cs

**Extension**: `WorkflowForge.Extensions.Instances`.

Starts three instances waiting on `("shipment-arrived", "dock-A")` and one waiting on `("shipment-arrived", "dock-B")`. A publish with a wrong key reaches nobody; one `PublishSignalAsync("shipment-arrived", "dock-A", payload)` fans out to all three dock-A waiters while the dock-B instance keeps waiting. Publish requires a provider implementing `IWorkflowInstanceQuery` (the in-memory provider does).

```csharp
var op = new WaitForSignalWorkflowOperation("shipment-arrived", "dock-A");
var delivered = await runner.PublishSignalAsync("shipment-arrived", "dock-A", payload: "containers");
```

---

### Sample 42: InstanceSignalDeliverySample.cs

**Extension**: `WorkflowForge.Extensions.Instances`.

Direct delivery resumes exactly one instance via an envelope carrying its id; Channel delivery queues envelopes through `ChannelWorkflowSignalDelivery`, and an envelope without an instance id publishes by (name, key) to every matching waiter. The channel isolates per-envelope failures through `SignalFailed` without stopping the drain loop.

```csharp
await direct.DeliverAsync(new WorkflowSignalEnvelope { InstanceId = id, SignalName = "approve" });
await channel.DeliverAsync(new WorkflowSignalEnvelope { SignalName = "approve", EventKey = "batch-7" });
```

---

## Key Patterns Across All Samples

- Almost every sample uses `foundry.Properties` for shared state.
- Class-based `WorkflowOperationBase` types are the default recommendation once logic grows past a short lambda.
- Twenty-two of the 42 samples reference an extension package (logging, resilience, observability, validation, audit, persistence, recovery, DI, instances, and similar).
- Two samples walk compensation in detail.
- The runtime still calls `RestoreAsync` on failure in every run.
- Configuration-focused samples are 9, 10, and 25.
- Sample 11 covers lifecycle events in detail.
- Sample 12 shows custom operation middleware.
- Several extensions add their own middleware internally.

---

## Sample Execution Order (Recommended)

Suggested order for a first read:

| Phase | Samples (numbers) |
|-------|---------------------|
| First runs | 1, 2, 4, 3 |
| Branching and parallelism | 5, 6, 8, 7 |
| Options, profiles, events, op middleware | 9, 10, 11, 12 |
| DI, chaining, services | 26, 32, 33 |
| Observability and validation | 13, 17, 23, 24, 25 |
| Resilience and lifecycle edge cases | 14, 28, 29, 30, 31, 27 |
| Persistence stack | 18, 21, 22, 16, 15 |
| Instances | 38, 39, 40, 41, 42 |
| Patterns and “everything on” | 20, 19 |

Within a phase you can reorder. Sample 19 assumes you have skimmed the extensions it stacks.

---

## Sample Coverage Matrix

| Feature | Sample(s) |
|---------|-----------|
| Basic workflow creation | 1 |
| Data passing (dictionary) | 2, 3, ALL |
| Class-based operations | 4, 20, ALL |
| Operation patterns | 20 |
| Conditional branching | 3, 5, 8 |
| ForEach loops | 6, 8 |
| Error handling | 7, 29, 30 |
| Built-in operations | 8 |
| Configuration | 9, 10, 25 |
| Events | 11 |
| Middleware (operation) | 12 |
| Middleware (workflow) | 27 |
| Logging (Serilog) | 13 |
| Resilience (Polly) | 14, 22 |
| OpenTelemetry | 15 |
| Health checks | 16 |
| Performance monitoring | 17 |
| Persistence | 18, 22 |
| Recovery | 21, 22 |
| Validation | 23 |
| Audit | 24 |
| Configuration-driven extensions | 25 |
| Dependency injection | 26 |
| Cancellation + timeout | 28 |
| ContinueOnError | 29 |
| Compensation behaviors | 30 |
| Foundry reuse | 31 |
| Output chaining | 32 |
| Service provider resolution | 33 |
| Workflow-level timeout | 34 |
| Automatic OpenTelemetry spans | 35 |
| Audit detail levels | 36 |
| Persistence triggers | 37 |
| Instances (signals, restart, SQLite concurrency, event-key fan-out, delivery modes) | 38, 39, 40, 41, 42 |
| Multi-extension stack | 19 |

---

## Related Documentation

- [Getting Started](getting-started.md) - Install and first workflow
- [Operations Guide](../core/operations.md) - Operation types and patterns
- [Extensions](../extensions/index.md) - Optional packages
- [Configuration](../core/configuration.md) - Options and appsettings
- [Events System](../core/events.md) - Lifecycle hooks
