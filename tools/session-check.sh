#!/usr/bin/env bash
# Session start: one line of evidence, exit 0. Anything wrong: the line names it, exit 1.
# Run from anywhere in the repo, on your working branch (never main).
cd "$(dirname "$0")/.." || exit 1
repo=Natheddai/mtg-engine
die() { echo "access: FAILED $*"; exit 1; }
branch=$(git symbolic-ref --short HEAD 2>/dev/null) || die "detached HEAD: check out your working branch"
[ "$branch" != main ] || die "on main: check out your working branch"
git fetch -q --depth=50 origin main || die "fetch: add_repo $repo, or check the Claude GitHub App row in claude.ai's GitHub settings"
anchor=$(git log -1 --format=%H origin/main -- HANDOFF.md)
git rev-parse -q --verify "$anchor^" >/dev/null || die "shallow clone: run git fetch --deepen=200 origin main, then this again"
stale=$(git diff --name-only "$anchor..origin/main" | grep -vE '\.md$|^(reports|rulings|dist)/' | head -3 | tr '\n' ' ')
[ -z "$stale" ] || die "State is stale: code changed after HANDOFF.md ($stale)"
since=$(git rev-list --count "$anchor..origin/main")
git push -q --dry-run origin "HEAD:$branch" >/dev/null 2>&1 || die "push dry-run to $branch (anchor ${anchor:0:7})"
ci() { # $1 = full commit hash
  local out
  out=$(gh api "repos/$repo/commits/$1/check-runs?per_page=100" \
    --jq '.check_runs | if length == 0 then "not run yet" elif all(.name | startswith("test") | not) then "no test run (a conflicted pull request gets only lint)" else (map(select(.status != "completed")) | length) as $open
      | (map(select(.status == "completed" and .conclusion != "success" and .conclusion != "skipped")) | map(.name) | join(",")) as $bad
      | if $bad != "" then "FAILED (" + $bad + ")" elif $open > 0 then "running" else "success (" + (length|tostring) + " runs)" end end' 2>/dev/null) || out="unreadable"
  echo "$out"
}
code=$(git log -1 --first-parent --format=%H origin/main -- . ':!reports' ':!rulings')
line="access: anchor ${anchor:0:7}, $since docs-only commits since, main $(git rev-parse --short origin/main), push dry-run ok to $branch, CI on ${code:0:7}: $(ci "$code")"
pr=$(gh api "repos/$repo/pulls?state=open&head=Natheddai:$branch" --jq '.[0].head.sha // empty' 2>/dev/null)
[ -z "$pr" ] || line="$line, PR head ${pr:0:7}: $(ci "$pr")"
echo "$line"
case "$line" in *FAILED*|*unreadable*) exit 1 ;; esac
