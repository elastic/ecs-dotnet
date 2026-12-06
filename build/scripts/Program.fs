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
    | GenerateReleaseNotes
    /// Undocumented, dependent target
    | GenerateApiChanges
    /// Undocumented, dependent target
    | CreateReleaseOnGithub

// https://github.com/dotnet/sdk/issues/53783: on a fresh CI runner the restore of a tool manifest can fail once and succeed the
// second time, so each target that runs a tool restores with a retry first.
let private runningOnCI = not (String.IsNullOrEmpty(Environment.GetEnvironmentVariable "CI"))

[<EntryPoint>]
let main argv =
    // make sure we run from the root of the repository, wherever the build was started
    Paths.Root |> ignore

    let app = RunnaApp<Target>("./build.sh", None)
    let cleanCheckout =
        app.Option<bool>("--clean-checkout", short = "-c", desc = "Skip the clean checkout check that guards the release/publish targets: -c false", defaultValue = true)
    let token = app.Option<string>("--token", desc = "Token to be used to authenticate with github", defaultValue = "")
    let commit = app.Option<string>("--commit", desc = "Commit hash to be used to fetch the logging spec", defaultValue = "main")

    let tokenArgs () = if String.IsNullOrEmpty token.Value then [] else [ "--token"; token.Value ]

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
                let settings = if runningOnCI then ["-s"; ".ci.runsettings"] else []
                sh $"dotnet test --filter FullyQualifiedName!~IntegrationTests {settings} -c Release -m:1 --logger:GitHubActions" }

        | Integrate ->
            target [Build] {
                let settings = if runningOnCI then ["-s"; ".ci.runsettings"] else []
                sh $"dotnet test --filter FullyQualifiedName~IntegrationTests {settings} -c Release -m:1 --logger:GitHubActions" }

        | UpdateSpec ->
            target [] {
                // the logging spec of elastic/ecs-logging, at the commit (or branch) asked for
                let url = $"https://raw.githubusercontent.com/elastic/ecs-logging/{commit.Value}/spec/spec.json"
                try
                    use client = new HttpClient()
                    use response = client.GetAsync(url).GetAwaiter().GetResult()
                    response.EnsureSuccessStatusCode() |> ignore
                    let specs = Path.Combine(Paths.Root.FullName, "tests", "Elastic.CommonSchema.Tests", "Specs")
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

        | GenerateApiChanges ->
            step [] {
                let! restored = succeeds $"dotnet tool restore"
                if not restored then sh $"dotnet tool restore"
                let! minver = lines $"dotnet minver -p canary.0 -m 0.1"
                let currentVersion = minver |> List.find (fun l -> not (l.StartsWith "MinVer:"))
                let output = Paths.RootRelative Paths.Output.FullName

                let packages =
                    Paths.Output.GetFiles("*.nupkg")
                    |> Seq.sortByDescending (fun f -> f.CreationTimeUtc)
                    |> Seq.map (fun p -> Path.GetFileNameWithoutExtension(Paths.RootRelative p.FullName).Replace("." + currentVersion, ""))
                    |> Seq.toList

                for package in packages do
                    let outputFile = Path.Combine(output, $"breaking-changes-{package}.md")
                    let firstKnown =
                        [ Paths.MainTFM; Paths.FallbackTFM ]
                        |> List.map (fun tfm -> tfm, $".artifacts/bin/{package}/release_{tfm}")
                        |> List.tryFind (fun (_, path) -> Directory.Exists path)
                    match firstKnown with
                    | None -> printfn "Skipping generating API changes for: %s" package
                    | Some (tfm, path) ->
                        let previous = $"previous-nuget|{package}|{currentVersion}|{tfm}"
                        let current = $"directory|{path}"
                        sh $"dotnet assembly-differ {previous} {current} -a true --target {package} -f github-comment --output {outputFile}" }

        | GenerateReleaseNotes ->
            step [] {
                let! restored = succeeds $"dotnet tool restore"
                if not restored then sh $"dotnet tool restore"
                let! minver = lines $"dotnet minver -p canary.0 -m 0.1"
                let currentVersion = minver |> List.find (fun l -> not (l.StartsWith "MinVer:"))
                let output = Paths.RootRelative (Path.Combine(Paths.Output.FullName, $"release-notes-{currentVersion}.md"))
                let repository = Paths.Repository.Split("/") |> Array.toList
                let auth = tokenArgs ()
                let labels = [ "--label"; "enhancement"; "New Features"; "--label"; "bug"; "Bug Fixes"; "--label"; "documentation"; "Docs Improvements" ]
                sh $"dotnet release-notes {repository} --version {currentVersion} {labels} {auth} --output {output}" }

        | CreateReleaseOnGithub ->
            step [] {
                let! restored = succeeds $"dotnet tool restore"
                if not restored then sh $"dotnet tool restore"
                let! minver = lines $"dotnet minver -p canary.0 -m 0.1"
                let currentVersion = minver |> List.find (fun l -> not (l.StartsWith "MinVer:"))
                let releaseNotes = Paths.RootRelative (Path.Combine(Paths.Output.FullName, $"release-notes-{currentVersion}.md"))
                let breaking =
                    Paths.Output.GetFiles("breaking-changes-*.md")
                    |> Seq.collect (fun f -> [ "--body"; Paths.RootRelative f.FullName ])
                    |> Seq.toList
                let repository = Paths.Repository.Split("/") |> Array.toList
                let auth = tokenArgs ()
                sh $"dotnet release-notes {repository} create-release --version {currentVersion} --body {releaseNotes} {breaking} {auth}" }

        | Release ->
            command {
                requires []
                composes [GeneratePackages; ValidatePackages; GenerateReleaseNotes; GenerateApiChanges] }

        | Publish ->
            command {
                requires [Release]
                composes [CreateReleaseOnGithub] }

    app.RunAsync(argv).GetAwaiter().GetResult()
