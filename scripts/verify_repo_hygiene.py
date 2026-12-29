#!/usr/bin/env python3
"""Fail if project-management artifacts are tracked in the repository."""

from __future__ import annotations

import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]

BANNED_PATHS = frozenset(
    {
        ".github/RELEASE_2.3.0_TRACKING.md",
        "docs/security/GITHUB_ISSUE_DRAFT.md",
    }
)
BANNED_PREFIXES = ("docs/security/advisory-drafts/",)


def tracked_files() -> list[str]:
    result = subprocess.run(
        ["git", "ls-files", "-z"],
        cwd=ROOT,
        capture_output=True,
        check=True,
    )
    return [p for p in result.stdout.decode("utf-8").split("\0") if p]


def find_violations() -> list[str]:
    violations: list[str] = []
    for path in tracked_files():
        rel = path.replace("\\", "/")
        name = rel.rsplit("/", 1)[-1].lower()
        if rel in BANNED_PATHS or rel.startswith(BANNED_PREFIXES):
            violations.append(rel)
        elif name.endswith(".md") and ("scorecard" in name or "audit" in name):
            violations.append(rel)
    return violations


def main() -> int:
    violations = find_violations()
    if violations:
        print("verify_repo_hygiene: FAILED", file=sys.stderr)
        for path in violations:
            print(f"  - tracked project artifact: {path}", file=sys.stderr)
        return 1
    print("verify_repo_hygiene: OK (no project artifacts tracked)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
