#!/usr/bin/env bash
# Release check (0.3.39, D74, review ENGINE-2026-12-12-191d33b Q6; walkthrough 2026-12-12-card-text-and-search-names §8.2).
# For the newest dist/engine-player-<v>/ and dist/engine-checkcard-<v>/ folders: read BUILD.txt (commit, sdk, command), build
# that commit in a git worktree with that SDK and command, and compare every published file the folder's SHA256SUMS lists byte
# for byte; PLAYER_API.md against docs/PLAYER_API.md at that commit; README.md and BUILD.txt by their sums. Any mismatch or
# missing file fails. Run from the repo root of a full clone (CI: fetch-depth 0). Only the newest version is checked.
set -euo pipefail
root=$(pwd)
v=$(ls -d dist/engine-player-*/ 2>/dev/null | sed -E 's#dist/engine-player-(.*)/#\1#' | sort -V | tail -n 1)
[ -n "$v" ] || { echo "DIST-CHECK FAIL: no dist/engine-player-* folder"; exit 1; }
work=$(mktemp -d); fail=0
bad() { echo "DIST-CHECK FAIL: $*"; fail=1; }
for kind in player checkcard; do
  dir="dist/engine-$kind-$v"
  [ -d "$dir" ] || { bad "$dir missing"; continue; }
  [ -f "$dir/BUILD.txt" ] || { bad "$dir/BUILD.txt missing"; continue; }
  grep -qE '  BUILD\.txt$' "$dir/SHA256SUMS" || bad "$dir/SHA256SUMS does not list BUILD.txt"
  (cd "$dir" && sha256sum -c --quiet SHA256SUMS) || bad "$dir: a file does not match SHA256SUMS"
  for f in "$dir"/*; do b=$(basename "$f"); [ "$b" = SHA256SUMS ] || grep -qE "  $b\$" "$dir/SHA256SUMS" || bad "$dir/$b is not in SHA256SUMS"; done
  commit=$(sed -nE 's/^commit ([0-9a-f]{40})$/\1/p' "$dir/BUILD.txt")
  sdk=$(sed -nE 's/^sdk ([0-9]+\.[0-9]+\.[0-9]+)$/\1/p' "$dir/BUILD.txt")
  cmd=$(sed -nE 's/^command (.*)$/\1/p' "$dir/BUILD.txt")
  [ -n "$commit" ] && [ -n "$sdk" ] && [ -n "$cmd" ] || { bad "$dir/BUILD.txt needs lines 'commit <40 hex>', 'sdk <x.y.z>', 'command ...'"; continue; }
  case "$cmd" in
    "dotnet publish src/MtgEngine -c Release -p:DebugType=none -o <out>"|"dotnet publish src/MtgEngine.Tests -c Release -p:UseAppHost=false -p:DebugType=none -o <out>") ;;
    *) bad "$dir/BUILD.txt: unexpected command '$cmd'"; continue ;;
  esac
  wt="$work/wt-$kind"; out="$work/out-$kind"
  git worktree add --detach "$wt" "$commit" > /dev/null 2>&1 || { bad "$dir: commit $commit not in this clone"; continue; }
  printf '{"sdk":{"version":"%s","rollForward":"disable"}}\n' "$sdk" > "$wt/global.json"   # untracked; pins the SDK only
  (cd "$wt" && have=$(dotnet --version) && [ "$have" = "$sdk" ]) || { bad "$dir: SDK $sdk not available"; continue; }
  (cd "$wt" && ${cmd/<out>/$out} -nologo -v q > "$work/build-$kind.txt" 2>&1) || { tail -n 20 "$work/build-$kind.txt"; bad "$dir: build failed"; continue; }
  while read -r sum name; do
    case "$name" in
      README.md|BUILD.txt) ;;                                                  # by sum only (checked above)
      PLAYER_API.md) git show "$commit:docs/PLAYER_API.md" | cmp -s - "$dir/$name" || bad "$dir/$name differs from docs/PLAYER_API.md at $commit" ;;
      *) if [ -f "$out/$name" ]; then cmp -s "$out/$name" "$dir/$name" || bad "$dir/$name differs from the rebuild of $commit"
         else bad "$dir/$name: the rebuild of $commit did not produce it"; fi ;;
    esac
  done < "$dir/SHA256SUMS"
  git worktree remove --force "$wt" > /dev/null 2>&1 || true
done
rm -rf "$work"
[ $fail -eq 0 ] && echo "DIST-CHECK: ALL MATCH (engine $v)" || exit 1
