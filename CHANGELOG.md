# Changelog

All notable changes to Bet.Extensions will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

Every merge to `master` that changes shipped code publishes a release; its notes come from the
`## [<version>]` section here (prereleases fall back to `## [Unreleased]`). Rename `[Unreleased]`
to the version GitVersion will produce before merging a release PR.

## [Unreleased]

## [4.1.0]

### Added

- GitHub Actions CI: `pr.yml` (build, test, pack, CHANGELOG check; bypass with the `skip-changelog` label), `publish.yml` (GitVersion, NuGet trusted publishing, GitHub Release: stable on merge to `master`, preview by manual run on `feat/`, `feature/` or `fix/` branches) and `pages.yml` (GitHub Pages site from `docs/`)
- `GitVersion.yml`: SimplyAgile release model, a single `master` branch with short-lived `feat/`, `feature/` and `fix/` branches
- Offline unit tests for every library, and `build/coverage.sh` to measure and enforce per-library line coverage
- `Bet.Extensions.AzureVault`: an internal test seam for the `KeyVaultClient` (no public API change)

### Changed

- CI moved from AppVeyor to GitHub Actions; the `dev` branch is retired
- Package versions come from GitVersion; `build/settings.props` no longer hardcodes a version (local builds are `0.0.0-local`)

### Fixed

- `OptionsValidationException.Message` returns the composed validation message
- `Configure<TOptions>(configureBinder, sectionName)` binds the named section, and defaults the section name to the options type name
- `AddAzureKeyVault` no longer throws when the `AzureVault` section is missing or empty
- Azure Storage: the SAS-token branch no longer passes the account name as the endpoint suffix (storage and DataProtection); `StorageBlob.GetAsync<T>(named, blobName)` passes its arguments in the right order; `StorageTable.ExistsAsync` returns `false` for a missing entity
- `CollectionExtensions.Batch` yields only the filled part of the last chunk
- `InMemoryStorage` keeps saved JSON readable and can be loaded more than once; `ModelLoader` no longer closes the stored stream; `MulticlassClassificationFoldsAverageMetricsResult` deserializes
- `FileCertificateStore.LoadAsync` reads relative names from `RootPath`

## [4.0.1]

Last release built by AppVeyor. See the [GitHub tags](https://github.com/kdcllc/Bet.Extensions/tags) for earlier versions.
