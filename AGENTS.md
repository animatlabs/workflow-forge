# AGENTS.md

This file provides guidance to Codex (Codex.ai/code) when working with code in this repository.

## Project

WorkflowForge is a dependency-free .NET workflow-orchestration library (`WorkflowForge` core + `WorkflowForge.Testing` + 14 `WorkflowForge.Extensions.*` packages). Core targets `netstandard2.0` and must stay dependency-free; extensions pull in NuGet packages only where needed.

## Commands

Solution: `WorkflowForge.sln`. SDK pinned via `global.json` (.NET 10, `rollForward: latestFeature`).

```bash
# Restore + build (Release is what CI uses; warnings are errors)
dotnet restore WorkflowForge.sln
dotnet build WorkflowForge.sln -c Release --no-restore

# Run all tests for one framework (most tests: net48;net8.0;net10.0 — always pass --framework)
# Packaging.Smoke is net8.0;net10.0 only (see docs/RELEASING.md § Test matrix). SDK 10 uses MTP via global.json.
dotnet test WorkflowForge.sln -c Release --framework net8.0

# Run a single test project
dotnet test tests/WorkflowForge.Tests/WorkflowForge.Tests.csproj -c Release --framework net8.0

# Run a single test / class (xUnit filter)
dotnet test tests/WorkflowForge.Tests/WorkflowForge.Tests.csproj -c Release --framework net8.0 --filter "FullyQualifiedName~WorkflowBuilderShould"

# Pack NuGet packages
dotnet pack WorkflowForge.sln -c Release --output ./packages
```

- `net48` runs on Windows only and does not collect coverage in CI.
- Test framework is **xUnit v3** (`xunit.v3`, test projects `OutputType=Exe`) with **Moq**; assertions are plain `Assert.*` (no FluentAssertions). Test classes follow the `*Should.cs` naming pattern (e.g. `WorkflowBuilderShould`).
- `Xunit`, `Moq`, and `WorkflowForge.Tests.Helpers` are global usings in test projects — don't re-import them.

## Conventions (non-obvious)

- Assemblies are signed with `WorkflowForge.snk`; keep public APIs XML-documented (enforced), async for all I/O, and unit-tested + parallel-safe.
- Build config is centralized in `src/Directory.Build.props` (nullable enabled, `LangVersion=latest`, deterministic, SourceLink, snupkg symbols, NuGet audit) and `tests/Directory.Build.props`. NuGet package versions are centralized (CPM) in `src/Directory.Packages.props`; the solution-root `Directory.Packages.props` re-exports it for projects outside `src/`.
- `.editorconfig`: 4-space indent, CRLF, Allman braces (open brace on new line), `var` when apparent, `_camelCase` private fields, system usings sorted first.
- **The package version is centralized** in `src/Directory.Build.props` (`<Version>`); all 16 packable projects (core + Testing + 14 extensions) inherit it and release under one number. Bump it there, then pack → sign → publish via the `workflow_dispatch` GitHub Action (an optional `version` input overrides `Version`+`PackageVersion` at pack time).
- Two extensions (`Resilience.Polly`, `Logging.Serilog`) ILRepack their third-party libs (via `ILRepack.targets`, Release-only). When bumping those libs, also declare any **new** transitive BCL/`Microsoft.Extensions.*` dependencies as regular (non-private) `PackageReference`s — ILRepack merges the lib but not its transitives, so undeclared ones cause runtime `FileNotFoundException`.

## Architecture

The core lives in `src/core/WorkflowForge/`. The API uses a forge/smithing metaphor — the static class `WorkflowForge` (`WorkflowForge.cs`) is the front door and exposes three dependency-free factories:

- `CreateWorkflow(name)` → fluent `WorkflowBuilder` → `.Build()` produces an **immutable `IWorkflow`** (blueprint: `Id`, `Name`, ordered `Operations`).
- `CreateSmith(...)` → `IWorkflowSmith` — the top-level orchestrator (recommended entry point).
- `CreateFoundry(...)` → `IWorkflowFoundry` — a standalone execution context for manual/low-level execution.

Core roles (all interfaces in `Abstractions/`):

| Concept | Interface / impl | Role |
|---------|------------------|------|
| Workflow | `IWorkflow` / `Workflow` | Immutable definition — data, not an executor |
| Operation | `IWorkflowOperation` / `WorkflowOperationBase` | One unit of work: `ForgeAsync` + `RestoreAsync` (compensation) |
| Foundry | `IWorkflowFoundry` / `WorkflowFoundry` | Isolated execution context; holds shared `Properties` (`ConcurrentDictionary`), logger, options, DI provider, operation pipeline, lifecycle events |
| Smith | `IWorkflowSmith` / `WorkflowSmith` | Orchestrates execution; pools/reuses foundries; enforces `MaxConcurrentWorkflows` |

Two middleware levels, both **Russian Doll** (first-registered = outermost):
- `IWorkflowMiddleware` — wraps the *entire* workflow; registered via `smith.AddWorkflowMiddleware`.
- `IWorkflowOperationMiddleware` — wraps *each operation*; registered on the foundry pipeline. Built-ins in `Middleware/` (error handling, logging, timing, operation/workflow timeout).

### Execution flow (`smith.ForgeAsync(workflow, ct)`)

1. Smith takes/creates a foundry from its pool, applies the concurrency semaphore, sets the current workflow.
2. Builds the workflow-level middleware chain, fires `WorkflowStarted`, then `foundry.ReplaceOperations(workflow.Operations)` + `foundry.ForgeAsync(ct)`.
3. Foundry runs operations sequentially; each is wrapped in the operation-middleware chain. `EnableOutputChaining` (option) feeds each output to the next operation's input. Progress is tracked in `Properties` under well-known keys in `Constants/FoundryPropertyKeys.cs`.
4. Per-operation `OperationStarted/Completed/Failed` and workflow-level `WorkflowStarted/Completed/Failed` events fire throughout (EventArgs in `Events/`).
5. **On failure** (non-cancellation): fires `WorkflowFailed`, then compensates by walking backward from the last completed operation calling each `RestoreAsync` with its cached output. `WorkflowOperationBase.RestoreAsync` is a no-op by default, so operations opt into compensation (Saga) by overriding it. `FailFastCompensation` / `ThrowOnCompensationError` control error propagation (`AggregateException`).
6. Foundry is reset and returned to the pool (or disposed if the pool is full).

### Key folders in `src/core/WorkflowForge/`

`Abstractions/` (interfaces), `Operations/` (`WorkflowOperationBase`, `Action/Delegate/Conditional/ForEach/Delay/Logging` operations), `Middleware/` (built-in middleware), `Options/` (`WorkflowForgeOptions` + per-middleware options), `Events/`, `Exceptions/` (`WorkflowForgeException` hierarchy), `Extensions/` (typed `Properties` accessors), `Loggers/`, `Constants/`.

### Testing operations

`src/core/WorkflowForge.Testing` provides `FakeWorkflowFoundry` — a real (non-mock) `IWorkflowFoundry` that runs operations and records `ExecutedOperations`, so single operations can be unit-tested without a smith or the full orchestration/compensation machinery. Use `Reset()` between cases and `TrackExecution(op)` when invoking an operation directly.

## Layout

`src/core/`, `src/extensions/`, `src/samples/WorkflowForge.Samples.BasicConsole` (42 runnable samples), `src/benchmarks/` (BenchmarkDotNet, incl. comparative vs Workflow Core / Elsa), `tests/` (one test project per package), `docs/` (architecture, extensions, performance, getting-started).
