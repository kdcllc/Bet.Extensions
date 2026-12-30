# Bet.Extensions Libraries

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.svg)](https://www.nuget.org/packages?q=Bet.Extensions)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

Documentation site: <https://kdcllc.github.io/Bet.Extensions/>

This goal of this repo is to provide with a reusable functionality for developing Microservices with Docker and Kubernetes.
These libraries extend `Microsoft.Extensions` and `Microsoft.Extensions` namespaces accordingly.

## Paid help

Do you need help upgrading, integrating or running these libraries in production, such as moving Azure Key Vault or Storage code to the track-2 SDKs and Azure.Identity, or upgrading to .NET 10? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[![buymeacoffee](https://www.buymeacoffee.com/assets/img/custom_images/orange_img.png)](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Machine Learning ([ML.NET](https://github.com/dotnet/machinelearning)) functionality

1. [`Bet.Extensions.ML`](./src/Bet.Extensions.ML/) - includes Machine Learning library around [ML.NET](https://github.com/dotnet/machinelearning).
2. [`Bet.Extensions.ML.Sentiment`](./src/Bet.Extensions.ML.Sentiment/) - Sentiment self-contained prediction engine to be used with any DotNetCore applications.
3. [`Bet.Extensions.ML.Spam`](./src/Bet.Extensions.ML.Spam/) - Spam self-contained prediction engine to be used with any DotNetCore applications.
4. [`Bet.Extensions.HealthChecks.ML`](./src/Bet.Extensions.HealthChecks.ML/) provides with HealthChecks ML.NET Models.
5. [`Bet.Extensions.ML.Azure`](./src/Bet.Extensions.ML.Azure/) provides with extensions methods for Azure Blob Storage Model monitoring and reload.

## Local development with Azure

The libraries authenticate through [Azure.Identity](https://learn.microsoft.com/dotnet/api/overview/azure/identity-readme) (`DefaultAzureCredential`). Locally, sign in with `az login`; inside containers, pass `AZURE_TENANT_ID`, `AZURE_CLIENT_ID` and `AZURE_CLIENT_SECRET` (or mount the `az login` session). In Azure, use a managed identity.

## Generic functionally that extends `Microsoft.Extensions` namespace

1. [`Bet.Extensions`](./src/Bet.Extensions/) - extends many DotNetCore classes.
2. [`Bet.Extensions.Options`](./src/Bet.Extensions.Options/) - extends Options with common functionality such as `Bind()` validations.
3. [`Bet.Extensions.Logging`](./src/Bet.Extensions.Logging/) - extends shared/common logging functionality.
4. [`Bet.Extensions.Hosting`](./src/Bet.Extensions.Hosting/) - extends generic functionality for `IHost`.
5. [`Bet.Extensions.AzureVault`](./src/Bet.Extensions.AzureVault/) - extends Azure Vault functionality.
6. [`Bet.Extensions.AzureStorage`](./src/Bet.Extensions.AzureStorage/) - extends managed identity (`Azure.Identity` `TokenCredential`) and regular access to Azure Storage Blob or Queue.
7. [`Bet.Extensions.HealthChecks`](./src/Bet.Extensions.HealthChecks/) - extends useful HealChecks for Kubernetes, including `Worker` tcp based healthchecks.
8. [`Bet.Extensions.HealthChecks.AzureStorage`](./src/Bet.Extensions.HealthChecks.AzureStorage/) - provides with HealthChecks Azure Storage
9. [`Bet.Extensions.DataProtection`](./src/Bet.Extensions.DataProtection/) - extends `DataProtection` to store encryption keys on Azure Storage Blob.
10. [`Bet.Extensions.Jwt`](./src/Bet.Extensions.Jwt/) - Provides a simple and a quick way to get started with JWT authentication for your app.

## Sample Applications

All of the sample applications are deployable to local Kubernetes Cluster.

1. [`Bet.Hosting.Sample`](./src/Bet.Hosting.Sample/) - DotNetCore Worker App that can run in Kubernetes as CronJob.

## Running tests and coverage

```bash
dotnet restore Bet.Extensions.sln
dotnet build Bet.Extensions.sln
dotnet test --project test/Bet.Extensions.UnitTest/Bet.Extensions.UnitTest.csproj
```

The libraries build for `netstandard2.0;net10.0`, and the .NET 10 SDK is pinned in `global.json`. Tests use xUnit v3 on the Microsoft Testing Platform, which `global.json` selects as the `dotnet test` runner, so no runsettings file or roll-forward setting is needed.

The tests are offline: Azure services are mocked, and the 3 tests tagged `Integration` are skipped.

Per-library line coverage is measured and enforced by `build/coverage.sh`:

```bash
bash build/coverage.sh                        # enforce thresholds
bash build/coverage.sh --no-threshold         # report only
bash build/coverage.sh --filter "FullyQualifiedName~Options"   # extra args go to dotnet test
```

- `COVERAGE_TOTAL_MIN` (default `70`) - minimum total line coverage, percent.
- `COVERAGE_PACKAGE_MIN` (default `50`) - minimum line coverage per library, percent.
- Exit codes: `0` pass, `1` threshold failure, `2` build or test failure, `3` no coverage file.

## Branching and releases

This repo uses a SimplyAgile release model with [GitVersion](https://gitversion.net/) (`GitVersion.yml`, GitHubFlow):

- `master` is the only long-lived branch. Work happens on short-lived `feat/*`, `feature/*` or `fix/*` branches merged by pull request.
- CI runs on GitHub Actions. `.github/workflows/pr.yml` builds, tests and packs every pull request into `master`, and fails when `src/` or `build/` changes without a `CHANGELOG.md` entry (label the PR `skip-changelog` to bypass).
- `.github/workflows/publish.yml` computes the version with GitVersion, builds, tests, packs, publishes to NuGet with [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing), and creates the GitHub Release (tag = version) with notes from `CHANGELOG.md`:
  - **Stable:** runs automatically on every push to `master` (a merged pull request) that touches `src/`, `build/`, `Directory.Build.*` or `GitVersion.yml`, for example `4.1.0`. You can also run it by hand on `master`.
  - **Preview:** runs only by hand. Open Actions > Publish CI/CD > Run workflow and pick a `feat/*`, `feature/*` or `fix/*` branch. It publishes a prerelease such as `4.2.0-my-branch.3` to NuGet and as a GitHub prerelease. Each new commit on the branch gives the next number. Runs on other branches fail.
- Versions: each release tag bumps the next patch. For a minor or major bump add `+semver: minor` or `+semver: major` to a commit message, or raise `next-version` in `GitVersion.yml`.
- `.github/workflows/pages.yml` deploys the `docs/` folder to GitHub Pages.

Preview the version locally:

```bash
dotnet tool restore
dotnet gitversion /showvariable SemVer
```

## About Docker Images

This repo is utilizing [King David Consulting LLC Docker Images](https://hub.docker.com/u/kdcllc):

- [kdcllc/dotnet-sdk:3.1](https://hub.docker.com/r/kdcllc/dotnet-sdk-vscode): - the docker image for templated `DotNetCore` build of the sample web application.

- [kdcllc/dotnet-sdk-vscode:3.1](https://hub.docker.com/r/kdcllc/dotnet-sdk/tags): the docker image for the Visual Studio Code In container development.

- [Docker Github repo](https://github.com/kdcllc/docker/blob/master/dotnet/dotnet-docker.md)

## References

- [How to split git repo and keep history of multiple projects](https://mattdufeu.co.uk/blog/how-to-split-git-repo-while-keeping-history-of-multiple-projects/)
