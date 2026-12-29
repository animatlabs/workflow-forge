# Public XML documentation (shipped libraries)

All projects under `src/` that set `GenerateDocumentationFile` (core, extensions, `WorkflowForge.Testing`)
**must document every public type and member**. Missing documentation is **CS1591**; note that
`EnforcePublicXmlDocs.props` (imported from `src/Directory.Build.targets`) promotes **all** compiler
warnings — not just CS1591 — to errors in those projects.

## Required shape (public API)

| Element | When |
|---------|------|
| `<summary>` | Every public type, member, and enum value |
| `<param>` | Every method/indexer parameter |
| `<returns>` | Non-`void` methods and operators with useful return semantics |
| `<exception cref="...">` | Document **every** exception type that can escape to callers (including `ArgumentNullException`, `InvalidOperationException`, `OperationCanceledException` when part of the contract) |
| `<remarks>` | Non-obvious behavior (recovery, concurrency, at-least-once side effects) |

## Patterns

- **Interfaces** carry the full contract; implementations may use `<inheritdoc />` or `<inheritdoc cref="IInterface.Member"/>`.
- Do **not** use self-referential `<inheritdoc cref="SameMethod"/>` — it produces empty NuGet/IDE docs.
- **Internal** helpers are not required to be documented unless they are `public` (they should not be).

## Out of scope

- `tests/`, `src/samples/`, and `src/benchmarks/` do not ship NuGet API docs and are excluded from Sonar coverage (`**/tests/**` in `build-test.yml`).