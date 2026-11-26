#!/usr/bin/env python3
"""Docs lint (session-start overhaul v2.3).

Two rules, both on CLAUDE.md ("Start"):

1. No version number (`\\d+.\\d+.\\d+` or `v\\d+.\\d+`) and no commit-hash-like
   token (7-40 contiguous hex characters, with at least one digit and one
   letter) anywhere in CLAUDE.md, unless the line carries the explicit
   `<!-- lint-ok -->` marker.
2. Every one-liner in CLAUDE.md's "## Hard rules" section is the *exact*
   heading of a `docs/INVARIANTS.md` entry (`### I<n> — <text>`), and that
   heading is not marked Superseded/Retired; and, in reverse, every
   non-retired heading has its one-liner in Start.

This is the whole lint, on purpose (proposal "Cheap enforcement"): no one has
to remember either rule, and it runs on every push, including docs-only ones.

Usage: python3 tools/docs-lint.py
Exit 0 on pass; exit 1 with every violation printed, one per line, on fail.
"""
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CLAUDE_MD = ROOT / "CLAUDE.md"
INVARIANTS_MD = ROOT / "docs" / "INVARIANTS.md"

LINT_OK = "<!-- lint-ok -->"
VERSION_RE = re.compile(r"\b\d+\.\d+\.\d+\b|\bv\d+\.\d+\b")
# 7-40 hex chars, at least one digit and one letter, on its own word boundary.
HASH_RE = re.compile(
    r"\b(?=[0-9a-f]{7,40}\b)(?=[0-9a-f]*\d)(?=[0-9a-f]*[a-f])[0-9a-f]{7,40}\b"
)
HEADING_RE = re.compile(r"^###\s+(I\d+)\s+—\s+(.+?)\s*$")
RULE_LINE_RE = re.compile(r"^-\s+(I\d+)\s+—\s+(.+?)\s*$")


def check_no_version_or_hash(text: str) -> list[str]:
    violations = []
    for i, line in enumerate(text.splitlines(), start=1):
        if LINT_OK in line:
            continue
        if VERSION_RE.search(line):
            violations.append(
                f"CLAUDE.md:{i}: version-number pattern found: {line.strip()!r}"
            )
        if HASH_RE.search(line):
            violations.append(
                f"CLAUDE.md:{i}: commit-hash-like token found: {line.strip()!r}"
            )
    return violations


def collect_invariant_headings(text: str) -> dict[str, bool]:
    """Returns {"I<n> — <title>": is_retired_or_superseded}."""
    headings: dict[str, bool] = {}
    lines = text.splitlines()
    for i, line in enumerate(lines):
        m = HEADING_RE.match(line)
        if not m:
            continue
        heading = f"{m.group(1)} — {m.group(2)}"
        retired = False
        for j in range(i + 1, min(i + 5, len(lines))):
            nxt = lines[j].strip()
            if not nxt:
                continue
            if nxt.startswith("Superseded by") or nxt.startswith("Retired:"):
                retired = True
            break
        headings[heading] = retired
    return headings


def collect_start_rules(text: str) -> list[str]:
    rules = []
    in_section = False
    for line in text.splitlines():
        if line.startswith("## Hard rules"):
            in_section = True
            continue
        if in_section and line.startswith("## "):
            break
        if in_section:
            m = RULE_LINE_RE.match(line)
            if m:
                rules.append(f"{m.group(1)} — {m.group(2)}")
    return rules


def main() -> int:
    violations: list[str] = []
    claude_text = CLAUDE_MD.read_text()
    invariants_text = INVARIANTS_MD.read_text()

    violations += check_no_version_or_hash(claude_text)

    headings = collect_invariant_headings(invariants_text)
    rules = collect_start_rules(claude_text)
    if not rules:
        violations.append(
            "CLAUDE.md: no '## Hard rules' one-liners found (section missing or empty)"
        )
    # Reverse check (ruling 5a5c02b §0.6): every non-retired heading has its
    # Start one-liner, so adding an invariant without one fails.
    for heading, retired in headings.items():
        if not retired and heading not in rules:
            violations.append(
                f"docs/INVARIANTS.md heading {heading!r} has no exact one-liner "
                f"in CLAUDE.md's Hard rules"
            )
    for rule in rules:
        if rule not in headings:
            violations.append(
                f"CLAUDE.md Hard rules: {rule!r} does not exactly match any "
                f"docs/INVARIANTS.md heading"
            )
        elif headings[rule]:
            violations.append(
                f"CLAUDE.md Hard rules: {rule!r} matches a Superseded/Retired "
                f"docs/INVARIANTS.md heading"
            )

    if violations:
        for v in violations:
            print(f"docs-lint: {v}")
        return 1

    print(f"docs-lint: OK ({len(headings)} invariant headings, {len(rules)} Start one-liners)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
