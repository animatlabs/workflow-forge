# Releasing WorkflowForge

All packages (core + `WorkflowForge.Testing` + the 14 extensions) release together under a single
version number. This document covers the prerequisites, the release checklist, the CI/CD pipeline
walkthrough, artifact/attestation verification, and rollback.

## Versioning model

The version is centralized in **`src/Directory.Build.props`** (`<Version>`). Every packable project
inherits it — there are no per-project `<Version>`/`<PackageVersion>` entries. `PackageVersion` is
derived from `Version` unless explicitly overridden.

The release workflow also accepts an optional `version` input (a `workflow_dispatch` parameter). When
supplied it overrides **both** `Version` and `PackageVersion` at pack time (and rebuilds so the
assembly version matches the package version). When omitted, the packages are packed at the version
committed in `src/Directory.Build.props`.

> Prefer bumping `src/Directory.Build.props` in a committed change and leaving the workflow input
> empty — that keeps the source of truth in git. Use the input only for ad-hoc/out-of-band packs.

## Public XML documentation

Shipped libraries (`src/core`, `src/extensions`, `WorkflowForge.Testing`) enforce **CS1591** at compile
time. See [`src/build/Documentation/README.md`](../src/build/Documentation/README.md) for summary,
`param`, `returns`, and `exception` expectations before adding public API on a release branch.

## Prerequisites

- Maintainer access to run the `Build and Test` workflow via **Run workflow** (`workflow_dispatch`).
- Approval rights on the `nuget-publish` GitHub Environment (NuGet publishing is gated on human approval).
- Approval rights on the `github-pages` GitHub Environment when running **Deploy Docs (GitHub Pages)**.
- `NUGET_API_KEY` and `SONAR_TOKEN` configured as repository secrets.
- A green `main` build: **`build-linux`** (net8 + net10 + Sonar) and **`build-windows-net48`**.

## Dependency governance

- Package versions are centralized in **`src/Directory.Packages.props`** (CPM). Projects outside
  `src/` pick it up through the solution-root `Directory.Packages.props`, which re-exports it;
  MSBuild's directory walk-up does the resolution, not an explicit import.
- Shipped libraries target **.NET Standard 2.0** (core and extensions). Test projects multi-target
  `net48`, `net8.0`, and `net10.0` to exercise consumer runtimes in CI.

### Test matrix (CI)

| Job | OS | `dotnet test -f` | Role |
|-----|----|------------------|------|
| `build-linux` | Ubuntu | `net8.0`, then `net10.0` | Modern consumer runtimes; includes **packaging smoke** |
| `build-windows-net48` | Windows | `net48` | .NET Framework 4.8 consumer runtime |

**Default:** every project under `tests/` targets `net48;net8.0;net10.0` unless noted below.

**Exception — `WorkflowForge.Packaging.Smoke.Tests`:** targets **`net8.0;net10.0` only** (no `#if NET48`
stubs). Those tests run `dotnet pack`, inspect `.nupkg` closure (`System.Reflection.Metadata`), and
spin up a **SDK console consumer** after restore. They run on **Linux** with the main test gate.
**net48 product coverage** comes from the full unit/integration suite on **`build-windows-net48`**
(same `netstandard2.0` assemblies customers get from NuGet). **NuGet layout** is further checked on
release via `verify_nuget_packages.py` after `dotnet pack`.

**Benchmarks:** Elsa comparative scenarios are skipped on net48 because the Elsa packages do not
support .NET Framework (csproj `Condition` + factory skip — not a shipped product limitation).

PRs run `python scripts/verify_release_consistency.py` on Linux after tests (sample counts, doc
phrase scan).

### Visual Studio: “packages out of date” and “consolidate”

`dotnet list package --outdated` will report **many** lines (often 30+) because NuGet compares resolved
versions to the **current latest** on nuget.org (including major jumps such as Microsoft.Extensions
**11.x**). That is **not** a release blocker for 2.3.0.

**Policy for shipped packages:**

| Check | Gate for 2.3.0 |
|-------|----------------|
| `dotnet list package --vulnerable --include-transitive` on `WorkflowForge.sln` | Must be **clean** (see `security-audit.yml`) |
| `Directory.Packages.props` pins for advisories (e.g. **YamlDotNet 18.1.2**, sample **10.0.16**) | Required |
| Bump every package to latest | **No** — only security + low-risk patch alignment in CPM |

**“Consolidate package versions” (often ~5 in VS)** usually means the same package id resolves to
**different versions** in different projects. Expected, intentional splits:

| Package family | Shipped libraries / tests | Sample app |
|----------------|---------------------------|------------|
| `Microsoft.Extensions.*` | **8.0.x** (netstandard2.0 extensions) | **10.0.16** (`VersionOverride` — security) |
| `System.Text.Json` | **9.0.10** in CPM (library graph) | **10.0.16** override |
| `Microsoft.Data.Sqlite` | *(not in shipped packages)* | **10.0.16** (transitively **`SQLitePCLRaw.*` 2.1.14**; no separate bundle ref) |

Use **`Microsoft.Data.Sqlite` ≥ 10.0.16** on the sample project. Older 10.0.x lines (e.g. 10.0.1)
still pulled **`bundle_e_sqlite3` 2.1.11** (GHSA-2m69-gcr7-jv3q). **10.0.16** fixes that via the
provider’s dependency graph only; no extra `SQLitePCLRaw` package reference is required.

Do **not** force-consolidate those to a single version without a **major** compatibility review.
Consolidate **within** the shipped graph by editing `src/Directory.Packages.props` only (patch bumps,
aligned `Microsoft.Extensions.Configuration*` versions, etc.).

## Comparative benchmarks (before publish)

After engine, dependency, or competitor-package changes (e.g. Elsa, WorkflowCore), rebuild and
re-validate scenarios, then re-run published numbers only if you intend to update
`docs/performance/` (plan: keep existing competitive claims tied to the 2.2.0 measurement run unless
you explicitly refresh them).

```powershell
dotnet build src/benchmarks/WorkflowForge.Benchmarks.Comparative -c Release -f net8.0
dotnet run --project src/benchmarks/WorkflowForge.Benchmarks.Comparative -c Release -f net8.0 -- --validate
# Full BDN run (long): omit --validate
dotnet run --project src/benchmarks/WorkflowForge.Benchmarks.Comparative -c Release -f net8.0 -- --scenario 1
```

CPM (Dec 2025): `WorkflowCore` 3.23.0, `Elsa.*` 3.11.3 (net8+ only).

## Sample smoke (manual, before publish)

```powershell
dotnet run --project src/samples/WorkflowForge.Samples.BasicConsole -f net8.0
```

Confirm persistence, validation (stage 2 amount rule), and health-check `using` disposal paths.

## Local pack smoke

```powershell
dotnet pack WorkflowForge.sln -c Release -o artifacts/pack-hygiene
```

Inspect ILRepack packages: no loose Serilog/Polly/OpenTelemetry DLLs under `lib/`, and
`THIRD-PARTY-NOTICES.txt` present. NuGet.org shows a **generated thin readme** (`nuget-readme.md`);
long package docs remain in each project’s `README.md` on GitHub.

**NuGet readme files (committed, regenerated before pack):**

| Artifact | Location |
|----------|----------|
| Template | `build/nuget-readme-template.md` |
| Per-package release-notes bullets | `build/nuget-package-release-notes.md` |
| Generated thin readme (one per package) | `src/**/nuget-readme.md` next to each packable `.csproj` |
| MSBuild wiring | `src/build/Packaging/NuGetReadme.targets` |

Regenerate all `nuget-readme.md` files after editing the template or release-notes file:

```powershell
python scripts/regenerate_nuget_readmes.py
```

`dotnet pack` also regenerates `nuget-readme.md` in each project folder before packing.

Automated pack + content check (all 16 packages):

```powershell
python scripts/verify_nuget_packages.py
```

Optional output folder and dependency listing for manual compare to a prior release:

```powershell
# Pack v2.1.2 into a separate folder first, then:
python scripts/verify_nuget_packages.py --output artifacts/pack-hygiene --baseline-dir artifacts/pack-2.1.2
```

`verify_nuget_packages.py` checks package *contents* (readme, third-party notices, dependency
diffs). Assembly reference closure — that every externally referenced assembly is either merged
in or declared as a NuGet dependency — is verified separately by
`tests/WorkflowForge.Packaging.Smoke.Tests/PackageClosureShould.cs`, and an end-to-end consumer
install/build/run is verified by `PackagingSmokeShould.cs` in the same project. Both run as part
of the normal test suite (net8.0/net10.0 only) and pack the solution themselves — no separate
invocation needed.

## Extension matrix (packable)

| Package | Ship TFM | ILRepack | Notes |
|---------|----------|----------|-------|
| WorkflowForge | netstandard2.0 | no | Core |
| WorkflowForge.Testing | netstandard2.0 | no | Test helpers |
| Extensions.* (14) | netstandard2.0 | see below | Extension packages |

ILRepack: `Resilience.Polly`, `Logging.Serilog`.

Compare packed `.nuspec` dependency floors against the previous NuGet release before publish.

## Release checklist

1. Decide the new version (SemVer).
2. Update `<Version>` in `src/Directory.Build.props`.
3. Update `CHANGELOG.md` (move items from *Unreleased* into the new version section).
4. Update the version line in root `README.md` if present.
5. Commit and open a PR; merge once **`build-linux`** and **`build-windows-net48`** are green.
6. Trigger the release: **Actions → Build and Test → Run workflow** on `main` (leave `version` empty
   to use the committed version, or set it to override).
7. Approve the `nuget-publish` environment when prompted (`publish=true`).
8. Verify the packages on NuGet.org and the attached build artifacts (below).
9. Deploy the docs: **Actions → Deploy Docs (GitHub Pages)** — the site rebuilds from `main` at the
   flat `/workflow-forge/` paths; the navbar version badge picks up the new version automatically.

## Pipeline walkthrough

### Every PR / push to `main`

[`.github/workflows/build-test.yml`](../.github/workflows/build-test.yml):

1. **`build-linux`** (`ubuntu-latest`) — Restore, Release build, `dotnet test` on **net8.0** and **net10.0**
   using SDK 10 **Microsoft.Testing.Platform** (see `global.json`). When Sonar runs: TRX via
   `--report-trx` / `--report-trx-filename` after `--`; **VS coverage XML** on **net10.0** only via
   `--coverage --coverage-output-format xml`; `sonar.cs.vscoveragexml.reportsPaths` in
   `sonarscanner begin` / `end`. Uploads TRX and `TestResults/**/*.xml` artifacts.
2. **`build-windows-net48`** (`windows-latest`) — Release build, then **`scripts/run_tests_net48.ps1`** (xUnit v3 executables; SDK 10 MTP cannot drive solution-wide `dotnet test -f net48`).

Documentation deploy is separate: [`.github/workflows/pages.yml`](../.github/workflows/pages.yml)
(manual `workflow_dispatch` only).

### Release (`workflow_dispatch`)

Same [`.github/workflows/build-test.yml`](../.github/workflows/build-test.yml) file:

1. **`release-pack`** (`ubuntu-latest`, every manual run) — Release build and pack to `./packages`, package verify
   (`verify_nuget_packages.py --skip-pack`), CycloneDX SBOM to `bom.json` (`dotnet tool restore` then
   `dotnet tool run dotnet-CycloneDX`, pinned in `.config/dotnet-tools.json`), upload `nuget-packages`.
2. **`publish`** (`windows-latest`, `needs: release-pack`) — when `publish=true`: download artifact,
   optional signing, provenance attestations, push to NuGet.org. Requires **`nuget-publish`** approval.

## Verifying artifacts and attestation

- Confirm every expected package is present in `./packages` (core + Testing + 14 extensions), all at
  the same version, each with a matching `.snupkg`.
- For the ILRepack packages, confirm the merged third-party assemblies are **not** shipped as separate
  files and that required transitive dependencies (e.g. `Microsoft.Bcl.TimeProvider` for Polly) are
  listed in the `.nuspec` `<dependencies>`.
- Verify provenance with the GitHub CLI:

  ```bash
  gh attestation verify <package>.nupkg --repo animatlabs/workflow-forge
  ```

## Rollback

NuGet packages cannot be deleted once published; they can only be **unlisted**. To roll back:

1. Unlist the affected versions on NuGet.org (they remain restorable by exact version but disappear
   from search/latest resolution).
2. Fix forward: bump `<Version>` to a new patch, correct the issue, and run the release again.

## Future signing options

Author (certificate) signing of the `.nupkg` (in addition to the current Sigstore build-provenance
attestation) can be added to the publish step when a code-signing certificate is available.

## Documentation (GitHub Pages)

Use **Settings → Pages → Source: GitHub Actions** so **Deploy Docs** can publish the full site (DocFX + Jekyll). If **Deploy from a branch** (`main` / `docs`) is selected, **`pages build and deployment`** runs Jekyll only on push and `/api/` will not match CI.

Before **Deploy Docs (GitHub Pages)** on `main` or a release branch:

```bash
python scripts/verify_docs_ci.py
```

This runs the same DocFX + Jekyll pipeline as `pages.yml` (flat site at `/workflow-forge/`, API
reference at `/workflow-forge/api/`) and checks API URL layout, branding regressions, and
deploy-output hygiene.
See `docs/README.md` for local preview (`python scripts/serve_docs_docker.py`) and `docfx/README.md` for DocFX-only details.
