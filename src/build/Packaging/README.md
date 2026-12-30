# Packaging & ILRepack policy

How WorkflowForge decides which third-party assemblies are ILRepack-merged into a shipped
package and which stay as NuGet dependencies. The automated guards live in
`ILRepack.ClosureVerify.targets` (per-project, wired through `ILRepackTargetsFile`) and in
`tests/WorkflowForge.Packaging.Smoke.Tests/PackageClosureShould.cs` (per-nupkg).

## Current merges

| Package | Merged assemblies | Notes |
|---|---|---|
| `WorkflowForge.Extensions.Resilience.Polly` | `Polly`, `Polly.Core` | Transitive BCL polyfills (`Microsoft.Bcl.*`, `System.*`) stay as flowing package references. |
| `WorkflowForge.Extensions.Logging.Serilog` | `Serilog`, `Serilog.Sinks.Console` | `System.Threading.Channels` and `System.Diagnostics.DiagnosticSource` stay as flowing package references. |

The pattern every merge must follow (see `ILRepack.targets` next to each csproj):

- Release-only (`Condition="$(Configuration.Contains('Release'))"`), with a
  `WorkflowForgeGuardReleasePack` target that fails any non-Release `dotnet pack`.
- Post-merge cleanup deletes the merged DLLs from the output directory.
- `WorkflowForgeIlRepackVerifyAssemblies` lists every merge input;
  `ILRepack.ClosureVerify.targets` fails the build if any is missing before cleanup.
- `KeyFile="$(AssemblyOriginatorKeyFile)"` re-signs the merged assembly with `WorkflowForge.snk`.
- A `THIRD-PARTY-NOTICES.txt` naming each merged library and its version ships in the package;
  `PackageClosureShould` asserts the notice matches the version pins in
  `src/Directory.Packages.props`.

## Dependency-closure inventory (2.3.0)

Every shipped package's third-party runtime closure, and why each dependency is merged or kept:

| Package | Third-party runtime dependencies | Verdict |
|---|---|---|
| `WorkflowForge` (core) | none | Nothing to merge. |
| `WorkflowForge.Testing` | none | Nothing to merge. |
| `Extensions.Audit` | `Microsoft.Extensions.Configuration.*`, `...DependencyInjection.Abstractions`, `...Options*` | Keep as references (see rule 1). |
| `Extensions.DependencyInjection` | `Microsoft.Extensions.*` (configuration, DI, hosting, options) | Keep as references (rule 1). |
| `Extensions.Instances` | `System.Text.Json`, `System.Threading.Channels`, `System.Runtime.CompilerServices.Unsafe` | Keep as references (rules 2 and 3). |
| `Extensions.Logging.Serilog` | `Serilog`, `Serilog.Sinks.Console` | **Merged.** |
| `Extensions.Observability.HealthChecks` | none | Nothing to merge. |
| `Extensions.Observability.OpenTelemetry` | `System.Diagnostics.DiagnosticSource` only (no `OpenTelemetry.Api`) | Keep as reference (rule 2). |
| `Extensions.Observability.Performance` | `System.ComponentModel.Annotations`, `System.Diagnostics.DiagnosticSource` | Keep as references (rule 2). |
| `Extensions.Persistence` | `Microsoft.Extensions.*` | Keep as references (rule 1). |
| `Extensions.Persistence.Relational` | `System.Text.Json` | Keep as reference (rule 3: typed values cross the public boundary). |
| `Extensions.Persistence.Sqlite` | `Microsoft.Data.Sqlite` (+ `SQLitePCLRaw.*`, native `e_sqlite3`) | Keep as references (native assets; see below). |
| `Extensions.Persistence.Recovery` | `Microsoft.Extensions.*` | Keep as references (rule 1). |
| `Extensions.Resilience` | `System.ComponentModel.Annotations`, `System.Threading.Tasks.Extensions` | Keep as references (rule 2). |
| `Extensions.Resilience.Polly` | `Polly` (+ `Polly.Core`) | **Merged.** |

### Why nothing else is merged

1. **`Microsoft.Extensions.*` must never be merged.** These assemblies' types
   (`IServiceCollection`, `IConfiguration`, `IOptions<T>`, ...) are the shared currency of the
   host application's DI ecosystem. A private merged copy would not type-match the consumer's,
   breaking registration and binding at runtime.
2. **`System.*` / `Microsoft.Bcl.*` platform polyfills must never be merged.** They are
   type-forwarded/unified with the platform itself; merging creates duplicate type identities
   (the same reason the existing merges declare them as flowing dependencies instead).
3. **`System.Text.Json` must never be merged**, even though it is managed-only. Its types cross
   the public boundary as `object` property values — `Extensions.Instances` reads
   `JsonElement` values out of persistence-deserialized snapshots
   (`WorkflowInstanceRunner.ReadInt32`). A merged copy would not match the
   consumer's `JsonElement`, silently breaking those paths. It is also a Microsoft-serviced
   library with independent security patches; a merged copy would freeze it.

No new ILRepack merge is recommended for 2.3.0: the only assemblies that fit the merge profile
(self-contained, no cross-boundary type identity, no native assets) are already merged.

## Relational/SQLite providers: do NOT ILRepack Microsoft.Data.Sqlite

`WorkflowForge.Extensions.Persistence.Sqlite` ships `Microsoft.Data.Sqlite` as a
regular (flowing) NuGet dependency. It is **not** ILRepacked, and neither is
`SQLitePCLRaw.*`:

- **Native assets cannot be merged.** `Microsoft.Data.Sqlite` depends on `SQLitePCLRaw.core`
  plus a bundle (e.g. `SQLitePCLRaw.provider.e_sqlite3.netstandard11` /
  `SQLitePCLRaw.bundle_e_sqlite3`) that carries the native `e_sqlite3` binaries
  (`e_sqlite3.dll`, `libe_sqlite3.so`, `libe_sqlite3.dylib`) per RID. ILRepack merges managed IL
  only; it cannot carry native assets, and repacking the managed `SQLitePCLRaw.core` breaks the
  native library resolution that loads `e_sqlite3` by convention at runtime.
- **Type identity across the raw layer.** `SQLitePCLRaw` types are shared between the provider,
  the bundle, and any other SQLite-consuming package in the consumer's graph; a private merged
  copy would not type-match.
- **Independent servicing.** `Microsoft.Data.Sqlite` is patched by Microsoft independently
  (including security fixes); a merged copy would pin and freeze it.

The same reasoning extends to any future provider dependency with native or RID-specific assets:
keep them as package references and let NuGet select the right native asset per RID.
