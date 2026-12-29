# CodeQL in this repository

## One setup only (required)

GitHub shows **CodeQL** more than once when **two modes are enabled at the same time**:

| What you see in Actions | Source |
|-------------------------|--------|
| **CodeQL** (this workflow) | `.github/workflows/codeql.yml` — **advanced** setup |
| **CodeQL - Code Quality** | GitHub **Code Quality** product (`dynamic/github-code-quality/codeql`) — PR inline comments from `github-code-quality[bot]` |
| **CodeQL** (dynamic `github-code-scanning/codeql`) | Managed security scanning when enabled at org level; repo **Default setup** API may still be **not-configured** |

If both run, uploads fail with:

> CodeQL analyses from advanced configurations cannot be processed when the default setup is enabled

**Pick one:**

### Option A — Advanced workflow only (recommended for this repo)

1. **Settings → Code security and analysis → Code scanning → CodeQL analysis**
2. Set **Default setup** to **Off** (or switch to advanced / disable default scanning).
3. Keep `.github/workflows/codeql.yml`.

### Option B — Default setup only (fewest Actions minutes)

1. Disable or delete `.github/workflows/codeql.yml`.
2. Leave **Default setup** enabled for C#.

Do **not** use Option A and B together.

## When this workflow runs (free-tier friendly)

- **Pull requests** targeting `main` (not every push to `release/*`)
- **Weekly** schedule (Monday 06:00 UTC)
- **Manual** `workflow_dispatch` when you need a scan before opening a PR

Push builds on `release/*` do **not** trigger CodeQL here; open a PR to `main` for CI + CodeQL.

## CodeQL vs Code Quality on pull requests

On PRs you may see **two** CodeQL-related workflows. That is normal and not the same as enabling **Default setup** twice:

| Actions name | Role |
|--------------|------|
| **CodeQL** | This repo’s [`.github/workflows/codeql.yml`](workflows/codeql.yml) — C# **security** (`security-extended`) |
| **CodeQL - Code Quality** | GitHub **Code Quality** — style/reliability inline review on the PR |

**Default setup** under **Settings → Code security → Code scanning** (shows **Set up** when off) is a third path; do **not** turn it on while `codeql.yml` is active (see conflict message above).

Code Quality **inline threads** stay on the PR until resolved or outdated by a fix; **merge does not** auto-clear repo-wide Code Quality findings in the Security tab.