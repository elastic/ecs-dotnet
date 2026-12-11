#!/usr/bin/env bash
# Check that every C# and F# file in the repository starts with the license header of .github/license-header.txt.
# Files that carry the license of their own origin are listed in scripts/license-header-exclude.txt.
set -o errexit -o nounset -o pipefail

top=$(cd "$(dirname "$0")/.." >/dev/null && pwd)
cd "$top"
header=.github/license-header.txt
lines=$(wc -l < "$header" | tr -d ' ')

errors=0
while IFS= read -r f; do
  if grep -qxF "$f" scripts/license-header-exclude.txt; then continue; fi
  if ! diff "$header" <(head -n "$lines" "$f") >/dev/null; then
    echo "check-license-headers: '$f' does not start with the license header, run scripts/add-license-headers.sh"
    errors=$((errors + 1))
  fi
done < <(git ls-files '*.cs' '*.fs')

[ "$errors" -eq 0 ]
