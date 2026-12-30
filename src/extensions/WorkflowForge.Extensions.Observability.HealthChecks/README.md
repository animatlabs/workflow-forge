# WorkflowForge.Extensions.Observability.HealthChecks

Expose memory, GC, thread-pool, and custom probes with the same `IHealthCheck` shape you use elsewhere, without taking a dependency on Microsoft's health-check package graph.

[![NuGet](https://img.shields.io/nuget/v/WorkflowForge.Extensions.Observability.HealthChecks.svg)](https://www.nuget.org/packages/WorkflowForge.Extensions.Observability.HealthChecks/)

## Install

```bash
dotnet add package WorkflowForge.Extensions.Observability.HealthChecks
```

Targets .NET Standard 2.0 or later.

## Quick Start

```csharp
using WorkflowForge;
using WorkflowForge.Extensions.Observability.HealthChecks;

using var foundry = WorkflowForge.CreateFoundry("MonitoredWorkflow");

// Create the health check service from the foundry
var healthService = foundry.CreateHealthCheckService(
    checkInterval: TimeSpan.FromSeconds(30));

// Run all registered health checks
var results = await healthService.CheckHealthAsync();

Console.WriteLine($"Overall status: {healthService.OverallStatus}");
foreach (var (name, result) in results)
{
    Console.WriteLine($"  {name}: {result.Status} - {result.Description}");
}
```

## Key points

- Ships WorkflowForge's `IHealthCheck` abstraction, not the full Microsoft health-check stack.
- Registers memory, GC, and thread-pool checks by default (`registerBuiltInHealthChecks: true`).
- `CreateHealthCheckService` lives on the foundry; interval is yours to choose.
- You can add any custom check that implements `IHealthCheck`.

## Built-in health checks

The `HealthCheckService` registers three built-in checks when `registerBuiltInHealthChecks` is true (the default):

| Check | Description | Default thresholds |
|-------|-------------|--------------------|
| `MemoryHealthCheck` | Monitors process memory usage | Degraded above 500 MB working set, Unhealthy above 1,000 MB |
| `GarbageCollectorHealthCheck` | Monitors GC pressure and collection counts | Degraded when lifetime Gen2/Gen0 ratio exceeds 5% |
| `ThreadPoolHealthCheck` | Monitors thread pool availability | Degraded above 75% busy worker threads, Unhealthy above 90% |

Thresholds are fixed in 2.3.0 and not configurable. They are absolute values, not
percentages of any container or machine limit, so size your hosts (or replace the
built-in checks with your own `IHealthCheck`) accordingly.

## Custom health check

```csharp
using WorkflowForge.Extensions.Observability.HealthChecks.Abstractions;

public class DatabaseHealthCheck : IHealthCheck
{
    public string Name => "Database";
    public string Description => "Checks database connectivity";

    public async Task<HealthCheckResult> CheckHealthAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Check your database connection
            await CheckDatabaseAsync(cancellationToken);
            return HealthCheckResult.Healthy("Database is reachable");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database unreachable", ex);
        }
    }
}

// Register custom checks
healthService.RegisterHealthCheck(new DatabaseHealthCheck());
```

## Health status

| Status | Meaning |
|--------|---------|
| `Healthy` | All checks pass |
| `Degraded` | Some checks report degraded performance |
| `Unhealthy` | One or more checks report failure |

```csharp
var result = await healthService.CheckHealthAsync("Memory");
if (result?.Status == HealthStatus.Unhealthy)
{
    logger.LogWarning("Memory health check failed: {Description}", result.Description);
}
```

[Health checks configuration](https://animatlabs.com/workflow-forge/core/configuration/)

You can surface results over ASP.NET Core `/health`, Application Insights, Prometheus, or your own dashboards.

## Shared observability settings

```csharp
using WorkflowForge.Extensions.Observability.Performance.Configurations;

var settings = new ObservabilitySettings { EnableHealthChecks = true };
var healthService = foundry.CreateHealthCheckServiceFromSettings(
    settings,
    checkInterval: TimeSpan.FromSeconds(30));
```


## Links

- [Getting Started](https://animatlabs.com/workflow-forge/getting-started/getting-started/)
- [Configuration Guide](https://animatlabs.com/workflow-forge/core/configuration/)
- [Extensions Overview](https://animatlabs.com/workflow-forge/extensions/)
- [Sample 16: Health Checks](https://github.com/animatlabs/workflow-forge/blob/main/src/samples/WorkflowForge.Samples.BasicConsole/README.md)
