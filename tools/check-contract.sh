#!/usr/bin/env bash
# Contract freshness (0.2.18 audit): every file in contract/ is either byte-checked against its
# source or on the explicit allowlist. Bytes, not JSON equality; a single trailing newline is the
# only tolerated difference (the CLI's stdout adds one; the frozen files were written without).
# Run from the repo root after building src/MtgEngine.Tests. Exit 0 = fresh, 1 = drift.
set -u
ENG=${ENG:-dotnet run --project src/MtgEngine.Tests --no-build --}
tmp=$(mktemp -d); fail=0
same() { [ "$(cat "$1")" = "$(cat "$2")" ] || { echo "DRIFT: $1 differs from $2"; fail=1; }; }
for f in contract/*; do
  b=$(basename "$f")
  case "$b" in
    COMPILER_README.md|examples) ;;                                  # allowlist: hand-written / frozen examples
    capabilities.json) $ENG capabilities > "$tmp/caps.json" 2>/dev/null; same "$f" "$tmp/caps.json" ;;
    oracle) same contract/oracle/ManifestOracle.cs.txt src/MtgEngine.Tests/ManifestOracle.cs ;;   # reference oracle (reads only the manifest)
    cards.json) same "$f" src/cards.json ;;
    card-dsl*) [ -f "src/schema/$b" ] && same "$f" "src/schema/$b" || { echo "DRIFT: no src/schema/$b for $f"; fail=1; } ;;
    schema-diff-v??-v??.json)
      o=$(echo "$b" | sed -E 's/^schema-diff-v(.)(.)-v(.)(.)\.json$/\1.\2/'); n=$(echo "$b" | sed -E 's/^schema-diff-v(.)(.)-v(.)(.)\.json$/\3.\4/')
      $ENG schema-diff "src/schema/card-dsl.v$o.json" "src/schema/card-dsl.v$n.json" > "$tmp/$b" 2>/dev/null
      same "$f" "$tmp/$b" ;;
    *) echo "DRIFT: $f is neither checked nor allowlisted"; fail=1 ;;
  esac
done
rm -rf "$tmp"
[ $fail -eq 0 ] && echo "contract fresh" || exit 1
