# WorkflowForge Polly Resilience Extension

Polly integration for WorkflowForge providing resilience patterns including circuit breakers, retries and timeouts for robust workflow execution.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Fixed:** retries no longer repeat a workflow **pause**; a pause is control flow, not a failure.
- **Fixed:** retry logging reports 1-based retry attempts.
- **Fixed:** options validation matches Polly (retry attempts 1–100, break/sampling durations at least 0.5s), timeout retries are consistent across entry points, and cancellation is rethrown without error logging.
- **Changed (intentional):** `PollyRetryOperation.RestoreAsync` bypasses the resilience pipeline so compensation is never retried, blocked by an open circuit, or timed out.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Resilience.Polly README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Resilience.Polly/README.md) on GitHub.

## Third-party notices

This package IL-merges third-party libraries. See `THIRD-PARTY-NOTICES.txt` in the nupkg.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Resilience.Polly
```
