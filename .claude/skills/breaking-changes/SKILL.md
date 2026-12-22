---
name: breaking-changes
description: Decide whether a change is breaking and label it. Use when labelling a PR, when a change touches public API or observable behaviour, or when the user mentions breaking changes, semver, or a major version.
---

# Breaking changes

Every PR carries a release label (the `pr-labels` check enforces at least one). release-drafter turns the labels into
the next version: `breaking` is a major release, `feature` or `enhancement` a minor one, anything else a patch
(`.github/release-drafter.yml`).

## Is it breaking?

Label it `breaking` when a consumer who upgrades must change something or gets different behaviour:

- a public type, member, parameter or overload is removed, renamed or changes signature, including the members of an
  interface that consumers implement (`IChannelCallbacks`, `IElasticsearchEventWriter`, `IEcsTextFormatterConfiguration`);
- a default, an output format (the ECS JSON of a document), or a thrown exception changes;
- a target framework is dropped, or a minimum dependency version rises enough to force consumers to upgrade.

These are not breaking: adding API, internal changes, fixing behaviour that contradicted the documentation (label
that `bug` and say so in the PR body).

The public API of every package is committed in `api/*.api` (`mise run api` writes it, `mise run verify-api` and `mise run ci`
check it). A change to those files in a pull request is a change to the public API: read the diff, it says what a consumer sees.
`mise run release` writes `build/output/breaking-changes-<package>.md`, the public API change of each package against its latest
release on nuget.org, and ends with a suggested version change.

## In the PR body

A `breaking` PR states what a consumer must change, in a **Breaking** line (see the pr skill).

## Labels

`.github/release-drafter.yml` says which labels sort a pull request into which release; it is the source of truth for them.
