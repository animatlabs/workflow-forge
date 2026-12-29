#!/usr/bin/env python3
"""Lightweight release consistency checks for WorkflowForge docs and samples."""

from __future__ import annotations

import re
import sys
from pathlib import Path

from verify_repo_hygiene import find_violations

ROOT = Path(__file__).resolve().parents[1]
PROGRAM_CS = ROOT / "src/samples/WorkflowForge.Samples.BasicConsole/Program.cs"
README = ROOT / "README.md"
DOCS = ROOT / "docs"
DOCS_INDEX = DOCS / "index.md"
DOCS_CONFIG = DOCS / "_config.yml"
DIRECTORY_BUILD_PROPS = ROOT / "src" / "Directory.Build.props"

# Keep in sync with scripts/verify_nuget_packages.py
EXPECTED_PACKAGES = 16

BANNED_PHRASES = ("roadmap", "planned for")


def sample_count_program() -> int:
    text = PROGRAM_CS.read_text(encoding="utf-8")
    return len(re.findall(r'\[\s*"\d+"\s*\]\s*=\s*new\s+\w+', text))


def sample_count_readme() -> int | None:
    text = README.read_text(encoding="utf-8")
    match = re.search(r"\*\*(\d+)\s+samples\*\*", text, re.IGNORECASE)
    return int(match.group(1)) if match else None


def package_count_readme() -> int | None:
    text = README.read_text(encoding="utf-8")
    match = re.search(r"Packages\s*\((\d+):", text, re.IGNORECASE)
    return int(match.group(1)) if match else None


def package_count_docs_index() -> int | None:
    if not DOCS_INDEX.is_file():
        return None
    text = DOCS_INDEX.read_text(encoding="utf-8")
    match = re.search(r"\*\*(\d+)\s+packages\*\*", text, re.IGNORECASE)
    return int(match.group(1)) if match else None


def props_version() -> str | None:
    match = re.search(
        r"<Version>([^<]+)</Version>",
        DIRECTORY_BUILD_PROPS.read_text(encoding="utf-8"),
    )
    return match.group(1).strip() if match else None


def docs_config_version() -> str | None:
    if not DOCS_CONFIG.is_file():
        return None
    match = re.search(
        r'^\s*wf_version:\s*"?([^"\n]+)"?',
        DOCS_CONFIG.read_text(encoding="utf-8"),
        re.MULTILINE,
    )
    return match.group(1).strip() if match else None


def find_banned_phrases() -> list[str]:
    hits: list[str] = []
    for path in sorted(DOCS.rglob("*.md")):
        rel = path.relative_to(ROOT)
        if "vendor" in rel.parts:
            continue
        lowered = path.read_text(encoding="utf-8").lower()
        for phrase in BANNED_PHRASES:
            if phrase in lowered:
                hits.append(f"{path.relative_to(ROOT)}: contains '{phrase}'")
    return hits


def main() -> int:
    errors: list[str] = []

    if not PROGRAM_CS.is_file():
        errors.append(f"Missing {PROGRAM_CS.relative_to(ROOT)}")
    if not README.is_file():
        errors.append(f"Missing {README.relative_to(ROOT)}")

    if not errors:
        program_n = sample_count_program()
        readme_n = sample_count_readme()
        if readme_n is None:
            errors.append("README.md: no '**N samples**' line found")
        elif program_n != readme_n:
            errors.append(
                f"Sample count mismatch: Program.cs has {program_n}, README says {readme_n}"
            )

        pkg_readme = package_count_readme()
        if pkg_readme is None:
            errors.append("README.md: no 'Packages (N:' line found")
        elif pkg_readme != EXPECTED_PACKAGES:
            errors.append(f"README package count {pkg_readme}, expected {EXPECTED_PACKAGES}")

        pkg_docs = package_count_docs_index()
        if pkg_docs is not None and pkg_docs != EXPECTED_PACKAGES:
            errors.append(f"docs/index.md package count {pkg_docs}, expected {EXPECTED_PACKAGES}")

    props_v = props_version()
    docs_v = docs_config_version()
    if props_v is None:
        errors.append("src/Directory.Build.props: no <Version> found")
    elif docs_v is None:
        errors.append("docs/_config.yml: no wf_version found")
    elif props_v != docs_v:
        errors.append(
            f"Version mismatch: src/Directory.Build.props is {props_v}, "
            f"docs/_config.yml wf_version is {docs_v}"
        )

    errors.extend(find_banned_phrases())
    errors.extend(
        f"tracked project artifact: {path}" for path in find_violations()
    )

    if errors:
        print("verify_release_consistency: FAILED", file=sys.stderr)
        for line in errors:
            print(f"  - {line}", file=sys.stderr)
        return 1

    print(
        f"verify_release_consistency: OK "
        f"(packages={EXPECTED_PACKAGES}, samples={sample_count_program()})"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())