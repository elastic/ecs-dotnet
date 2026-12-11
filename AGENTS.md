# Working in ecs-dotnet

`mise` bootstraps the toolchain and is the entry point: `mise install` once (it reads the .NET SDK from `global.json`),
then `mise run <task>`. `mise tasks ls` lists them. Each task runs one target of the build project in `build/scripts`
(F#, on [Runna](https://github.com/nullean/runna)); `./build.sh <target>` (`build.bat` on Windows) is the same thing.

| Task | What it does |
|---|---|
| `mise run build` | Clean, then build the solution (Release) |
| `mise run test` | Build, then run the unit tests (everything except `*IntegrationTests`) |
| `mise run integrate` | Build, then run the integration tests, which start an Elasticsearch themselves |
| `mise run api` | Build Release and write the public API of each package to `api/`; run it after an intended API change |
| `mise run verify-api` | Build Release and fail when `api/` does not match the public API (part of `mise run ci`) |
| `mise run update-spec` | Fetch the ECS logging spec into `tests/Elastic.CommonSchema.Specs` |
| `mise run format` | Format the C# code with curb (CI fails a pull request that `mise run format-check` would change) |
| `mise run pack` | Pack the NuGet packages and validate them |
| `mise run release` | Pack and validate the packages and report the public API changes against the last release. Does not publish |
| `mise run lint-workflows` | Lint the GitHub workflows with actionlint and zizmor |
| `mise run ci` | What CI runs on a push: formatting check, build, public API check, unit tests, packages |
| `mise run clean` | Delete build output |

Add `-s` to run a target without the targets it depends on (`mise run test -s`). After changing a target of the build
project, run `mise run wrappers` to regenerate `.runna/`. To run one test project:
`dotnet test --project tests/<project>/<project>.csproj -c Release`.

## Layout

- `src/Elastic.CommonSchema`: the ECS types and their System.Text.Json serialization (source generated, AOT compatible).
  `tools/Elastic.CommonSchema.Generator` generates the types from the ECS spec.
- `src/Elastic.CommonSchema.{Serilog,NLog,Log4net}` and `src/Elastic.Extensions.Logging*`: formatters, layouts and the
  `ILoggerProvider` that turn a log event into an ECS document.
- `src/Elastic.Ingest.Elasticsearch.CommonSchema`, `src/Elastic.{Serilog.Sinks,NLog.Targets}`: the channels and the
  sinks that ship ECS documents to Elasticsearch through `Elastic.Ingest.Elasticsearch` and `Elastic.Transport`.
- `src/Elastic.Apm.*`, `src/Elastic.Serilog.Enrichers.Web`: enrichers that add APM and web request fields.
- `tests/`: TUnit tests on Microsoft.Testing.Platform. The `*IntegrationTests` projects run against a real Elasticsearch they start themselves (`mise run integrate`); the rest are unit tests (`mise run test`). `benchmarks/`: BenchmarkDotNet (`Elastic.CommonSchema.Benchmarks`) and a probe of the latency, throughput and blocking of the shippers (`Elastic.Shippers.Probe`).
- `docs/`: the docs-builder site.

## Rules that bite

- **Warnings are errors** (`TreatWarningsAsErrors`), NuGet audit warnings included: a dependency with a known
  vulnerability fails restore until it is updated.
- **Target frameworks**: the libraries target `netstandard2.0`, `netstandard2.1`, `net8.0`, `net10.0` and `net11.0`, so .NET
  Framework and .NET Standard apps keep working (Elastic.Transport and Elastic.Ingest target them too). Exceptions:
  `Elastic.Apm.*` has no `netstandard2.1`, and `Elastic.Serilog.Enrichers.Web` is ASP.NET Core only (`net8.0` and later).
  The tests, examples and tools run on `net10.0`. `global.json` pins the .NET 11 SDK, which builds all of them. Code in a
  library must compile on every target; PolySharp supplies the newer language attributes below `net8.0`, and the
  `System.Text.Json` and `System.Diagnostics.DiagnosticSource` packages come in on `netstandard`.
- **Package versions** live in `Directory.Packages.props`. A project says `<PackageReference Include="X" />` and no version.
- **The public API is committed** in `api/*.api`, one file per package (per target framework when they differ). A change to a public
  type or member shows up as a change to those files in the pull request: run `mise run api` and commit the result, and label the
  pull request `breaking` when `.claude/skills/breaking-changes` says it is.
- **A refactor keeps behaviour identical**, diagnostics and output included. Compare test counts per target framework
  before and after, and break the code on purpose to see the tests fail.
- **Every pull request carries a release label** (`pr-labels` checks it). `release-drafter` keeps a draft release from the
  labels of merged pull requests: `breaking` is a major release, `feature` and `enhancement` a minor one, anything else a
  patch. `.claude/skills/breaking-changes` says what is breaking. `scripts/sync-labels.sh` makes the repository's labels
  match `.github/labels.tsv`.
- **Nothing is released from a pull request.** Publishing the draft releases: it creates the tag, and `release.yml` pushes
  the packages to nuget.org. `.claude/skills/releasing` says how: publish the latest draft with `gh`, and only when the
  user asks. Do not create tags or releases by hand.
