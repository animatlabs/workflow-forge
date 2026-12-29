# WorkflowForge Resilience Extension

Resilience extension for WorkflowForge workflow engine. Provides retry strategies and a built-in circuit-breaker policy for robust workflow execution.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Added:** built-in `CircuitBreakerPolicy` configured by `CircuitBreakerSettings`, including half-open probes, state-change events and rolling failure windows.
- **Fixed:** a workflow **pause** is treated as control flow — retry strategies no longer repeat it and the circuit-breaker middleware no longer counts it as a failure.
- **Fixed:** caller **cancellation** rethrows without error logging.
- **Fixed:** exponential backoff caps the delay before conversion so large attempt counts no longer overflow.
- **Removed:** unused public log-message and property-name constant holders.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Resilience README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Resilience/README.md) on GitHub.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Resilience
```
