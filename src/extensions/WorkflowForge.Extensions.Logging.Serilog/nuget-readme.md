# WorkflowForge Serilog Extension

Serilog adapter for WorkflowForge providing professional structured logging capabilities with rich context and correlation.

## What's new in 2.3.0

- WorkflowForge **2.3.0** — see [CHANGELOG](https://github.com/animatlabs/workflow-forge/blob/main/CHANGELOG.md) on GitHub.
- All packages ship a single **netstandard2.0** `lib` asset.
- **Fixed:** `BeginScope` forwards caller state to Serilog, matching the MEL adapter.
- **Removed:** unused public log-message and property-name constant holders.

## Full documentation

Guides, samples, and the long-form package readme: [WorkflowForge.Extensions.Logging.Serilog README](https://github.com/animatlabs/workflow-forge/blob/main/src/extensions/WorkflowForge.Extensions.Logging.Serilog/README.md) on GitHub.

## Third-party notices

This package IL-merges third-party libraries. See `THIRD-PARTY-NOTICES.txt` in the nupkg.

## Install

```bash
dotnet add package WorkflowForge.Extensions.Logging.Serilog
```
