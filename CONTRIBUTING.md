# Contributing to this project

This project has adopted the code of conduct defined by the Contributor Covenant to clarify expected behavior in our community.
For more information see the [.NET Foundation Code of Conduct](https://dotnetfoundation.org/code-of-conduct).

## Prerequisites

This project is actively developed using the following software.
It is highly recommended that anyone contributing to this library use the same
software.

1. [Visual Studio 2022][VS]
2. [Node.js][NodeJs] v20 (oldest LTS)

### Optional additional software

Some projects in the Visual Studio solution require optional or 3rd party components to open.
They are not required to build the full solution from the command line using MSBuild,
but installing this software will facilitate an enhanced developer experience in Visual Studio.

1. [Node.js Tools for Visual Studio][NodeJsTools]

All other dependencies are acquired via NuGet or NPM.

The ecosystem adapters additionally use the pinned `rust-toolchain.toml`, Go 1.22,
Java 17, and Gradle 8.8 or newer when they are built locally.

## Building

To build this repository from the command line, you must first execute our init.ps1 script,
which downloads NuGet.exe and uses it to restore packages.
Assuming your working directory is the root directory of this git repo,
and you are running Windows PowerShell, the command is:

    ./init.ps1

## Testing

You can use `dotnet test` to build and/or test the repo.

The managed reftable interoperability tests invoke Git to create local repositories,
clones, and worktrees. They require Git 2.51 or newer on PATH and do not use the network.

There may be tests that are known to be unstable or have special requirements. These can be avoided by running tests using the [dotnet-test-cloud.ps1](tools/dotnet-test-cloud.ps1) script *after* running `dotnet build`.

After the normal restore and build, run the cross-ecosystem parity tests and
create the same packages as CI:

```powershell
tools/Build-EcosystemAdapters.ps1 -Configuration Release
```

This repo opts out of the template's NativeAOT test publishing (`PublishNativeAOTTests` is `false` in [test/Directory.Build.props](test/Directory.Build.props)) and has no `test/AotCompatibilityTest` project,
because the shipping packages (the library, MSBuild task, `nbgv` tool and Cake addin) depend on MSBuild, NuGet, LibGit2Sharp and reflection-based JSON serialization, which are not NativeAOT-compatible.

## Releases

Use `nbgv tag` to create a tag for a particular commit that you mean to release.
[Learn more about `nbgv` and its `tag` and `prepare-release` commands](https://dotnet.github.io/Nerdbank.GitVersioning/docs/nbgv-cli.html).

Push the tag.

### GitHub Actions

When your repo is hosted by GitHub and you are using GitHub Actions, you should create a GitHub Release using the standard GitHub UI.
Having previously used `nbgv tag` and pushing the tag will help you identify the precise commit and name to use for this release.

After publishing the release, the `.github/workflows/release.yml` workflow will be automatically triggered, which will:

1. Find the most recent `.github/workflows/build.yml` GitHub workflow run of the tagged release.
1. Upload the `deployables-Linux` artifact from that workflow run to your GitHub Release.
1. Any nuget packages in the `deployables-Linux` artifact will be pushed to nuget.org.
1. Publish the Rust crates to crates.io using Trusted Publishing.

The workflow is written to leverage NuGet.org Trusted Publishing.
You should set `NUGET_USER` as a repo secret to satisfy Trusted Publishing requirements.

The workflow also attaches the verified `ecosystem-deployables` files.
The native Rust workspace, including its Cargo integrations, uses the existing Trusted Publishing flow.
Java artifacts are signed and published to Maven Central, then the Gradle plugin is uploaded to the Plugin Portal.
Configure registry ownership and the publishing/signing secrets before the first Java release.
Go publication consists of creating its immutable module tag.
Follow the
[ecosystem first-publication checklist](docfx/docs/ecosystem-releases.md)
instead of adding registry secrets to pull-request builds.

### Azure Pipelines

When your repo builds with Azure Pipelines, use the `azure-pipelines/release.yml` pipeline.
Trigger the pipeline by adding the `auto-release` tag on a run of your main `azure-pipelines.yml` pipeline.

## Tutorial and API documentation

Markup links are checked in CI with [mlc](https://github.com/becheran/mlc).
CI retries the check twice after a delay to tolerate transient errors from external hosts, such as HTTP 503 responses.
Run `mlc` from the repository root to use the same settings, configured in `.mlc.toml`.

API and hand-written docs are found under the `docfx/` directory and are built by [docfx](https://dotnet.github.io/docfx/).

You can make changes and host the site locally to preview them by switching to that directory and running the `dotnet docfx --serve` command.
After making a change, you can rebuild the docs site while the localhost server is running by running `dotnet docfx` again from a separate terminal.

DocFX metadata extraction suppresses `NU1901` through `NU1904` in `docfx/docfx.json` to match the nonfatal NuGet audit warning policy in `.github/workflows/build.yml`.
DocFX otherwise turns MSBuild workspace warnings into fatal documentation warnings under `--warningsAsErrors`.
Normal builds still report these audit warnings, and other documentation warnings remain fatal in CI.

The `.github/workflows/docs.yml` GitHub Actions workflow publishes the content of these docs to github.io if the workflow itself and [GitHub Pages is enabled for your repository](https://docs.github.com/en/pages/quickstart).

## Pull requests

Pull requests are welcome! They may contain additional test cases (e.g. to demonstrate a failure),
and/or product changes (with bug fixes or features). All product changes should be accompanied by
additional tests to cover and justify the product change unless the product change is strictly an
efficiency improvement and no outwardly observable change is expected.

In the master branch, all tests should always pass. Added tests that fail should be marked as Skip
via `[Fact(Skip = "Test does not pass yet")]` or similar message to keep our test pass rate at 100%.

 [VS]: https://www.visualstudio.com/downloads/
 [NodeJs]: https://nodejs.org
 [NodeJsTools]: https://www.visualstudio.com/vs/node-js/

## Updating dependencies

This repo uses Renovate to keep dependencies current.
Configuration is in the `.github/renovate.json` file.
[Learn more about configuring Renovate](https://docs.renovatebot.com/configuration-options/).

When changing the renovate.json file, follow [these validation steps](https://docs.renovatebot.com/config-validation/).

If Renovate is not creating pull requests when you expect it to, check that the [Renovate GitHub App](https://github.com/apps/renovate) is configured for your account or repo.

## Merging latest from Library.Template

### Maintaining your repo based on this template

The best way to keep your repo in sync with Library.Template's evolving features and best practices is to periodically merge the template into your repo:

```ps1
git fetch
git checkout origin/main
./tools/MergeFrom-Template.ps1
# resolve any conflicts, then commit the merge commit.
git push origin -u HEAD
```

[pwsh]: https://learn.microsoft.com/powershell/scripting/install/installing-powershell
