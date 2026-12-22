#!/usr/bin/env bash
# Check that every NuGet package the solution resolves, transitive ones included, has a license on the green list of
# Elastic's open source policy (https://codex.elastic.dev/r/open-source/elastic-product-policy), as .github/licenses/allowed.json lists them.
#   overrides.json  a package that carries its license as a URL or a file instead of an SPDX expression: what its repository says
#   ignored.json    the policy's exception for the Microsoft .NET Library License, which applies to libraries we do not
#                   distribute (Microsoft.NETCore.Platforms is an empty metapackage that restore pulls in, the code coverage
#                   extension is a test tool that is not shipped)
set -o errexit -o nounset -o pipefail

top=$(cd "$(dirname "$0")/.." >/dev/null && pwd)
cd "$top"

dotnet tool restore >/dev/null || dotnet tool restore >/dev/null
dotnet restore ecs-dotnet.slnx --verbosity quiet

# docs.csproj, Specification.csproj and .github.csproj have no packages and no assets file
dotnet nuget-license --input ecs-dotnet.slnx --include-transitive \
  --allowed-license-types .github/licenses/allowed.json \
  --override-package-information .github/licenses/overrides.json \
  --ignored-packages .github/licenses/ignored.json \
  --exclude-projects-matching "*docs.csproj;*Specification.csproj;*.github.csproj" \
  --output Table
