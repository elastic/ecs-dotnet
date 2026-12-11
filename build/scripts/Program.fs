// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

module Program

open System
open System.IO
open System.Net.Http
open Nullean.Runna.Fs
open Proc.Fs

type Target =
    /// Clean known output locations
    | Clean
    /// Run build
    | Build
    /// Run build, then the unit tests
    | Test
    /// Run build, then the integration tests
    | Integrate
    /// Build Release and write the public API to api/, run it after an intended API change
    | Api
    /// Build Release and fail when api/ does not match the public API
    | VerifyApi
    /// Updates the logging spec
    | UpdateSpec
    /// Run build, tests, and create and validate the packages shy of publishing them
    | Release
    /// Run the full release
    | Publish
    /// Undocumented, dependent target
    | PristineCheck
    /// Undocumented, dependent target
    | GeneratePackages
    /// Undocumented, dependent target
    | ValidatePackages
    /// Undocumented, dependent target
    | GenerateApiChanges

// https://github.com/dotnet/sdk/issues/53783: on a fresh CI runner the restore of a tool manifest can fail once and succeed the
// second time, so each target that runs a tool restores with a retry first.
let private runningOnCI = not (String.IsNullOrEmpty(Environment.GetEnvironmentVariable "CI"))

// The test projects (TUnit on Microsoft.Testing.Platform) under tests/: the unit tests, or the integration tests that start an
// Elasticsearch themselves.
let private testProjects (integration: bool) =
    Directory.GetFiles(Path.Combine(Paths.Root.FullName, "tests"), "*Tests.csproj", SearchOption.AllDirectories)
    |> Array.filter (fun p -> Path.GetFileNameWithoutExtension(p).EndsWith "IntegrationTests" = integration)
    |> Array.sort
    |> Array.toList

[<EntryPoint>]
let main argv =
    // make sure we run from the root of the repository, wherever the build was started
    Paths.Root |> ignore

    let app = RunnaApp<Target>("./build.sh", None)
    let cleanCheckout =
        app.Option<bool>("--clean-checkout", short = "-c", desc = "Skip the clean checkout check that guards the release/publish targets: -c false", defaultValue = true)
    let commit = app.Option<string>("--commit", desc = "Commit hash to be used to fetch the logging spec", defaultValue = "main")

    app.Default Build

    app.Bind <| function
        | Clean ->
            target [] {
                if Paths.Output.Exists then Paths.Output.Delete true
                sh $"dotnet clean" }

        | Build ->
            target [Clean] { sh $"dotnet build -c Release" }

        | Test ->
            target [Build] {
                for project in testProjects false do
                    // the full path of the project file: with a relative path a multi-targeted project is looked up twice
                    sh $"dotnet test --project {project} -c Release --no-build --report-github" }

        | Integrate ->
            target [Build] {
                for project in testProjects true do
                    sh $"dotnet test --project {project} -c Release --no-build --report-github" }

        | UpdateSpec ->
            target [] {
                // the logging spec of elastic/ecs-logging, at the commit (or branch) asked for
                let url = $"https://raw.githubusercontent.com/elastic/ecs-logging/{commit.Value}/spec/spec.json"
                try
                    use client = new HttpClient()
                    use response = client.GetAsync(url).GetAwaiter().GetResult()
                    response.EnsureSuccessStatusCode() |> ignore
                    let specs = Path.Combine(Paths.Root.FullName, "tests", "Elastic.CommonSchema.Specs")
                    File.WriteAllBytes(Path.Combine(specs, "spec.json"), response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult())
                    File.WriteAllText(Path.Combine(specs, "spec_version.txt"), commit.Value)
                with ex -> printfn "Could not update logging spec: %O" ex }

        | PristineCheck ->
            step [] {
                let! status = text $"git status --porcelain"
                match cleanCheckout.Value, String.IsNullOrWhiteSpace status with
                | _, true -> printfn "The checkout folder does not have pending changes, proceeding"
                | false, _ -> printfn "Checkout is dirty but -c false was specified to ignore this"
                | _ -> failwith "The checkout folder has pending changes, aborting" }

        | GeneratePackages ->
            step [] {
                let output = Paths.RootRelative Paths.Output.FullName
                sh $"dotnet pack -c Release -o {output}" }

        | ValidatePackages ->
            step [] {
                let! restored = succeeds $"dotnet tool restore"
                if not restored then sh $"dotnet tool restore"
                // the version MinVer derives, without its own diagnostics lines
                let! minver = lines $"dotnet minver -p canary.0 -m 0.1"
                let version = minver |> List.find (fun l -> not (l.StartsWith "MinVer:"))
                let! sha = text $"git rev-parse HEAD"
                let informational = if Paths.IncludeGitHashInInformational then sprintf "%s+%s" version (sha.Trim()) else version

                let output = Paths.RootRelative Paths.Output.FullName
                let packages =
                    Paths.Output.GetFiles("*.nupkg")
                    |> Seq.sortByDescending (fun f -> f.CreationTimeUtc)
                    |> Seq.map (fun p -> Paths.RootRelative p.FullName)
                    |> Seq.toList
                let windowsOnCI = if runningOnCI && OperatingSystem.IsWindows() then ["-r"; "true"] else []

                // nupkg-validator loads every lib/<tfm> assembly of the package, so on a runtime older than the newest target
                // it cannot read that one. Let it run on the newest runtime that is installed.
                Environment.SetEnvironmentVariable("DOTNET_ROLL_FORWARD", "LatestMajor")
                Environment.SetEnvironmentVariable("DOTNET_ROLL_FORWARD_TO_PRERELEASE", "1")

                for package in packages do
                    sh $"dotnet nupkg-validator {package} -v {informational} -k {Paths.SignKey} -t {output} {windowsOnCI}" }

        | Api ->
            target [] {
                let! restored = succeeds $"dotnet tool restore"
                if not restored then sh $"dotnet tool restore"
                sh $"dotnet build -c Release"
                sh $"dotnet assembly-differ api -o api" }

        | VerifyApi ->
            target [] {
                let! restored = succeeds $"dotnet tool restore"
                if not restored then sh $"dotnet tool restore"
                sh $"dotnet build -c Release"
                sh $"dotnet assembly-differ api --verify api" }

        | GenerateApiChanges ->
            step [] {
                let! restored = succeeds $"dotnet tool restore"
                if not restored then sh $"dotnet tool restore"
                let! minver = lines $"dotnet minver -p canary.0 -m 0.1"
                let currentVersion = minver |> List.find (fun l -> not (l.StartsWith "MinVer:"))
                let output = Paths.RootRelative Paths.Output.FullName

                // each package against the release before it: what a consumer of the last release has to change
                for package in Paths.Output.GetFiles("*.nupkg") do
                    let id = Path.GetFileNameWithoutExtension(package.Name).Replace("." + currentVersion, "")
                    let outputFile = Path.Combine(output, $"breaking-changes-{id}.md")
                    let nupkg = Paths.RootRelative package.FullName
                    sh $"dotnet assembly-differ release {nupkg} -f github-comment --output {outputFile}" }

        | Release ->
            command {
                requires []
                composes [GeneratePackages; ValidatePackages; GenerateApiChanges] }

        | Publish ->
            command {
                requires [Release]
                composes [] }

    app.RunAsync(argv).GetAwaiter().GetResult()
