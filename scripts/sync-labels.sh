#!/usr/bin/env bash
# Make the release labels of the repository match .github/labels.tsv (name, color, description): create or update each one.
# Labels that are not in the file are listed, not deleted; pass --prune to delete them.
#   scripts/sync-labels.sh [owner/repo] [--prune]
set -euo pipefail

repo="${1:-elastic/ecs-dotnet}"
prune="${2:-}"
here="$(cd "$(dirname "$0")/.." && pwd)"
file="$here/.github/labels.tsv"

names=""
while IFS=$'\t' read -r name color description; do
  [ -z "$name" ] && continue
  gh label create "$name" --repo "$repo" --color "$color" --description "$description" --force >/dev/null
  echo "ok      $name"
  names="$names"$'\n'"$name"
done < "$file"

gh label list --repo "$repo" --limit 500 --json name --jq '.[].name' | while IFS= read -r existing; do
  case "$existing" in v[0-9]*) continue ;; esac # the version labels of the earlier releases
  if ! grep -qxF "$existing" <<<"$names"; then
    if [ "$prune" = "--prune" ]; then
      gh label delete "$existing" --repo "$repo" --yes >/dev/null
      echo "deleted $existing"
    else
      echo "extra   $existing (kept; --prune deletes it)"
    fi
  fi
done
