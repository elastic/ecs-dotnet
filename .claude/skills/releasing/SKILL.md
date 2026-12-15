---
name: releasing
description: Use when asked to release, tag, or publish a new ecs-dotnet version, or to look at what the next release will contain.
---

# Releasing ecs-dotnet

A draft of the next release always exists: `release-drafter` rebuilds it on every push to `main` from the labels of the
merged pull requests (`.github/release-drafter.yml`), and `pr-labels` makes sure every pull request has one. So a
release is publishing the latest draft. Do not write notes, create tags or create releases by hand.

## Release

Publishing is irreversible (it pushes to nuget.org), so only do it when the user asks for a release.

1. Find the draft and show it to the user: its version and its notes.

   ```
   gh release list -R elastic/ecs-dotnet --limit 3
   gh release view <version> -R elastic/ecs-dotnet
   ```

2. Publish it:

   ```
   gh release edit <version> -R elastic/ecs-dotnet --draft=false
   ```

That creates the tag on `main` (the bare version, never `v1.2.0`) and starts `release.yml` (`release: published`), which runs `ci.yml` on the tag: it builds
and validates the packages of the tag, pushes the packages to nuget.org (short-lived key from trusted publishing), and adds the public API changes to the release body. Watch it with
`gh run list -R elastic/ecs-dotnet --workflow release.yml --limit 1`.

## If the draft is wrong

Fix the labels, not the body: `gh pr edit <num> -R elastic/ecs-dotnet --add-label <label>`, then
`gh workflow run release-drafter.yml -R elastic/ecs-dotnet` to rebuild the draft. The version follows the
highest label since the last release: `breaking` is major, `feature` or `enhancement` minor, anything else patch. To
release another version, ask the user, who changes the tag of the draft in the GitHub UI.
