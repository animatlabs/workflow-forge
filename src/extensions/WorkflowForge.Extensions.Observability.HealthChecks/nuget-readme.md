# WorkflowForge Health Checks Extension

Health monitoring and diagnostics extension for WorkflowForge providing comprehensive health checks, dependency monitoring, and system status reporting for production workflows.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Added:** `CreateHealthCheckServiceFromSettings` wires the shared `ObservabilitySettings.EnableHealthChecks` switch.
- **Fixed:** health-check execution propagates caller **cancellation** instead of reporting Unhealthy.
- **Fixed:** disposal no longer races an in-flight periodic check; registered checks are disposed after the active check finishes.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Observability.HealthChecks README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Observability.HealthChecks/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Observability.HealthChecks
```
