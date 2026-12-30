# WorkflowForge OpenTelemetry Extension

OpenTelemetry integration for WorkflowForge providing distributed tracing, metrics collection, and observability instrumentation for comprehensive workflow monitoring and debugging.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Added:** `EnableOpenTelemetryFromSettings` wires the shared `ObservabilitySettings.EnableTracing` switch.
- **Fixed:** a workflow **pause** no longer marks spans as errors; paused spans carry a `workflowforge.paused` tag.
- **Fixed:** the memory gauge disposes its `Process` handle.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Observability.OpenTelemetry README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Observability.OpenTelemetry/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Observability.OpenTelemetry
```
