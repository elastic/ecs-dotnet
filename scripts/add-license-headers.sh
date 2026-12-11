#!/usr/bin/env bash
# Put the license header of .github/license-header.txt on the C# and F# files that do not start with it.
# Files in scripts/license-header-exclude.txt are left alone. A byte order mark is dropped, the header goes first.
set -o errexit -o nounset -o pipefail

top=$(cd "$(dirname "$0")/.." >/dev/null && pwd)
cd "$top"
header=.github/license-header.txt
lines=$(wc -l < "$header" | tr -d ' ')

while IFS= read -r f; do
  if grep -qxF "$f" scripts/license-header-exclude.txt; then continue; fi
  if diff "$header" <(head -n "$lines" "$f") >/dev/null; then continue; fi
  tmp=$(mktemp)
  { cat "$header"; echo; LC_ALL=C sed '1s/^\xEF\xBB\xBF//' "$f"; } > "$tmp"
  cat "$tmp" > "$f"
  rm -f "$tmp"
  echo "added: $f"
done < <(git ls-files '*.cs' '*.fs')
