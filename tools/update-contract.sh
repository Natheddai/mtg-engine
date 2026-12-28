#!/usr/bin/env bash
# Writes the contract/ copies from their sources (tools/check-contract.sh checks them).
# A file is rewritten only when its content differs. Frozen files are never touched.
set -eu
cd "$(dirname "$0")/.."
export MtgKeepDebugChecks=true   # the same Release build as the test commands in CLAUDE.md
dotnet build -c Release src/MtgEngine.Tests -nologo -v q >/dev/null || { echo "build failed"; exit 1; }
eng() { dotnet run -c Release --project src/MtgEngine.Tests --no-build -- "$@"; }
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
put() { if [ ! -f "$2" ] || [ "$(cat "$1")" != "$(cat "$2")" ]; then cp "$1" "$2"; echo "updated $2"; fi; }
eng capabilities > "$tmp/capabilities.json"; put "$tmp/capabilities.json" contract/capabilities.json
eng examples-v06 "$tmp/ex" >/dev/null
for f in "$tmp"/ex/*; do put "$f" "contract/examples-v06/$(basename "$f")"; done
for f in contract/examples-v06/*; do [ -f "$tmp/ex/$(basename "$f")" ] || { rm "$f"; echo "removed $f"; }; done
put src/MtgEngine.Tests/ManifestOracle.cs contract/oracle/ManifestOracle.cs.txt
eng verdicts-random > "$tmp/verdicts.jsonl"; put "$tmp/verdicts.jsonl" contract/oracle/verdicts-random-2000.jsonl
put src/cards.json contract/cards.json
# the newest schema, and its diff against the one before
read -r prev new < <(ls src/schema/card-dsl.v0.*.json | sed -E 's/.*\.v0\.([0-9]+)\.json/\1/' | sort -n | tail -n 2 | tr '\n' ' ') || true
put "src/schema/card-dsl.v0.$new.json" "contract/card-dsl.v0.$new.json"
eng schema-diff "src/schema/card-dsl.v0.$prev.json" "src/schema/card-dsl.v0.$new.json" > "$tmp/diff.json" \
  || { echo "schema-diff refused the version step v0.$prev -> v0.$new"; exit 1; }
put "$tmp/diff.json" "contract/schema-diff-v0$prev-v0$new.json"
echo "contract copies written"
