# WorkflowForge Performance Extension

Performance monitoring and profiling extension for WorkflowForge providing detailed metrics, execution timing, memory usage tracking, and performance optimization insights for production workflows.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Added:** `EnablePerformanceMonitoringFromSettings` wires the shared `ObservabilitySettings.EnablePerformance` switch.
- **Changed:** `ObservabilitySettings` now lives in the core `WorkflowForge` package; this package forwards the type and preserves the 2.2.0 `IValidatableObject` validation contract, so existing references keep resolving.
- **Removed:** unused public log-message and property-name constant holders.
- **Fixed:** `EnablePerformanceMonitoring` throws its documented `InvalidOperationException` when the foundry has no service store.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Observability.Performance README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Observability.Performance/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Observability.Performance
```
