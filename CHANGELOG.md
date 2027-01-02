# Changelog

All notable changes to Bet.Extensions will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

Every merge to `master` that changes shipped code publishes a release; its notes come from the
`## [<version>]` section here (prereleases fall back to `## [Unreleased]`). Rename `[Unreleased]`
to the version GitVersion will produce before merging a release PR.

## [Unreleased]

## [5.1.0]

### Added

- Tests: guard tests for each fix in this release

### Changed

- **Behavior change:** `Bet.Extensions.AzureStorage`: `StorageBlob` stores enum values by name as `text/plain` (was the numeric JSON form); legacy numeric values are still read
- **Behavior change:** `Bet.Extensions.LetsEncrypt`: the Azure account and certificate stores are registered only by `ConfigureAcmeAccountWitAzureStorageStore` and `ConfigureCertificateWithAzureStorageStore`
- `Bet.Extensions.AzureStorage`: `StorageBlob` writes `DateTimeOffset` in "O" format; other simple types are unchanged (current culture)
- `Bet.Extensions`: `IsSimpleType` returns `true` for enums and `Nullable<TEnum>`, and throws `ArgumentNullException` for a null type
- Build: `PackageReadmeFile` and package validation apply only to packable projects, so `Bet.Hosting.Sample` no longer gets them
- Tests: the test project is free of StyleCop, AD0001 and RCS1075 warnings

### Fixed

- `Bet.Extensions.AzureStorage`: `StorageBlob` reads of `Nullable<T>`, `Guid`, `TimeSpan` and `DateTimeOffset` no longer throw
- `Bet.Extensions.ML.Azure`: `AzureStorageModelLoader` always stores model results as JSON, so string and enum results now load
- `Bet.Extensions.HealthChecks`: fixed a dispose/publish race in the TCP socket publisher; a normal shutdown logs no Critical message
- `Bet.Extensions.LetsEncrypt`: file stores no longer need Azure storage, and each named client selects its own stores

## [5.0.1]

### Added

- `SUPPORT.md` with free community help and paid help from King David Consulting, a "Paid help" contact link in the GitHub issue chooser, and a "Paid help" section in the root README and in every package README
- Every package now packs its README and declares the MIT license (`PackageLicenseExpression`); the old `PackageLicense` property was invalid and left packages without a license (#3)
- `GetMaskedDebugView`, `DebugConfigurations` and `DebugConfigurationsWithSerilog` have overloads that take an allow-list of key patterns to show; every other value stays masked
- `Bet.Extensions.LetsEncrypt`: README section for `IAppServiceCertificateBinder` (registered, not called by the library)

### Changed

- Package validation now compares against the 5.0.0 baseline for every package; the per-project `CompatibilitySuppressions.xml` files are removed
- Package READMEs use a plain text link for Buy Me a Coffee and absolute links, so they render on nuget.org
- `src` code is free of StyleCop and CS1573 warnings; no behavior change

### Fixed

- `Bet.Extensions.ML`: `CsvRecordMapper` without a header now orders properties of derived types deterministically, base type properties first and then derived ones in declaration order, for read, write columns and header. The old order depended on metadata tokens that cannot be compared between types, so it was not stable
- `Bet.Extensions`: the sync short-read path of `EmbeddedResource` now has a test
- `Bet.Extensions.HealthChecks`: the TCP socket publisher starts its listener once, follows host shutdown, and logs no error when it is cancelled; it is disposed with the host
- `Bet.Extensions.LetsEncrypt`: the Azure ARM client factory no longer changes the injected `ArmClientOptions`, keeps transport and retry settings when the cloud is overridden, and caches the default credential per tenant
- `Bet.Extensions.AzureStorage`: a container SAS URI keeps its container as the default container
- `Bet.Extensions.AzureAppConfiguration`: XML docs name `DefaultAzureCredential`

## [5.0.0]

### Breaking changes

- Target frameworks: libraries build for `netstandard2.0;net10.0` (`LetsEncrypt` was `netstandard2.1`; `Testing` was `netcoreapp3.1;net5.0;net6.0`); `Bet.Hosting.Sample` targets `net10.0`. The SDK is .NET 10 (`global.json`); nullable reference types are on in every library, so public signatures carry nullability annotations (for example `JsonExtensions.Deserialize<T>` and `Convert<T>` return `T?`)
- Azure SDK track 1 to track 2 (`Azure.Identity`, `Azure.Storage.*`, `Azure.Security.KeyVault.*`, `Azure.ResourceManager.*`); `Microsoft.Azure.Services.AppAuthentication` / `AzureServiceTokenProvider` and `AppAuthentication` connection strings are removed in favor of `DefaultAzureCredential`
- `Bet.Extensions.AzureStorage`: `CloudBlockBlob`/`CloudBlobContainer` become `BlobClient`/`BlobContainerClient`; `GetAllAsync` returns `BlobItem` from a flat listing; `CloudQueue`/`CloudQueueMessage` become `QueueClient`/`QueueMessage` (`Peek` returns `PeekedMessage`, `StorageQueue.SendAsync` takes `BinaryData`); `CloudTable`/`TableQuery<T>` become `TableClient` with LINQ expression or OData filters; table batch results are `Response<IReadOnlyList<Response>>`, grouped by partition key with at most 100 per transaction; table `GetAsync` returns `T?`; table generics require a class, `ITableEntity` and `new()`; `DeleteAsync` takes `ITableEntity`; `PublicAccessType` is replaced by `Azure.Storage.Blobs.Models.PublicAccessType` (default `None`, applied on create); `StorageAccountOptions.CloudStorageAccount` becomes `Account`; `CloudQueueMessageExtensions` becomes `QueueMessageExtensions` (`Convert<T>` for `QueueMessage`, `PeekedMessage` and `BinaryData`, returning `T?`); `StorageFileProvider` throws `ArgumentException` when `Account` is missing; the health checks call `GetPropertiesAsync` on the container or queue instead of `GetServicePropertiesAsync`
- `Bet.Extensions.AzureVault`: `PrefixKeyVaultSecretManager` moves to the `Bet.Extensions.AzureVault` namespace and both managers derive from `KeyVaultSecretManager`; `AzureVaultOptions.TenantId` is required for client-secret credentials; with the default `tokenAuthRetry=2` startup waits 3 s then 9 s before falling back when no credential is available; `usePrefix: true` with a null hosting environment name throws; a malformed `BaseUrl` no longer throws, it falls back and adds no vault source
- `Bet.Extensions.DataProtection`: uses `BlobClient` and `TokenCredential` instead of `CloudStorageAccount` and `KeyVaultClient`; an unparseable `ConnectionString` without `Name` throws `ArgumentException` (the value is not echoed); a malformed `ConnectionString` with `Name` falls through to name-based auth; a null builder or options throws `ArgumentNullException`; an empty `KeyVaultKeyId` throws `InvalidOperationException`; the SAS token trims a leading `?`
- `Bet.Extensions.LetsEncrypt`: track-1 and `AppAuthentication` removed, authentication uses `DefaultAzureCredential` scoped by tenant; `AzureDnsChallenge.DnsAuthorizationAsync`/`DnsPreconditionAsync` take an optional `CancellationToken` (binary-breaking); `AzureAuthenticationOptions.AzureCloudInstance` maps to an ARM environment (`AzurePublic`, `AzureChina`, `AzureUSGovernment`; others throw); a missing DNS zone throws `InvalidOperationException` instead of `NullReferenceException`
- Telemetry moves to OpenTelemetry: `AddApplicationInsights` (both overloads), `AddAzureLogAnalytics`, `ApplicationInsightsOptions` and `AzureLogAnalyticsOptions` are removed; use `AddOpenTelemetry` (the `ApplicationInsights` configuration section becomes `OpenTelemetry`); `DebugConfigurations` and `DebugConfigurationsWithSerilog` print `key=***` instead of values (see `GetMaskedDebugView`)
- `Bet.Extensions.HealthChecks`: the `Microsoft.Azure.Storage.Blob`, `AppAuthentication` and `Microsoft.Extensions.Http.Polly` references are removed; retries use Polly v8 (`AddHealthCheckResilience`, `HealthCheckResilienceHandler`); both targets retry 408, 429 and 5xx
- `Bet.Extensions.ML`: CsvHelper 34; `CsvConfiguration` in `FileHelper` and `EmbeddedResourceHelper` signatures becomes `Bet.Extensions.ML.Helpers.CsvReadOptions`; `BadDataFound`, `HeaderValidated` and `MissingFieldFound` are removed; an empty `Delimiter` throws; `SourceLoaderFile.Delimiter` defaults to `,` (was empty); `ModelPoolLoader` throws `InvalidOperationException` without a service provider; `InMemoryStorage` and `ModelLoader` throw `InvalidOperationException` on a null deserialization result; `AddMachineLearningModels` and `AddMachineLearningHostedService` require `IConfiguration`
- `Bet.Extensions`: a missing embedded resource in `EmbeddedResource.GetAsString` throws `FileNotFoundException` (was `ArgumentNullException`); `ReloadToken.RegisterChangeCallback` takes `Action<object?>` and `object?`; `StreamExtensions.ToByteArrayAsync` and `EmbeddedResource` read the full stream and throw `EndOfStreamException` when it ends before `Length` (was a zero-padded array)
- `Bet.Extensions.Options`: `ConfigureOptions<TOptions>` without an `IConfiguration` registration throws `InvalidOperationException` when the options are resolved
- `Bet.Extensions.Testing`: depends on `xunit.v3.extensibility.core`; `ITestOutputHelper` moves from `Xunit.Abstractions` to `Xunit`, so consumers update their usings and move to xUnit v3
- `Bet.Hosting.Sample`: Azure Key Vault is no longer enabled by default; Helm `MSI_*` settings become `AZURE_*`

### Added

- Package validation (`EnablePackageValidation`) checks every library against the 4.0.1 baseline; reviewed breaks are recorded in each project's `CompatibilitySuppressions.xml` (`Bet.Extensions.Testing` has no baseline)
- `GetMaskedDebugView`, `AddOpenTelemetry`, `AddHealthCheckResilience` and `HealthCheckResilienceHandler`
- `Bet.Extensions.LetsEncrypt`: `IAppServiceCertificateBinder` (not yet called) and a four-argument `AzureDnsChallenge` constructor

### Changed

- CI and the Dockerfile build on the .NET 10 SDK; GitVersion `next-version` is `5.0.0`
- Tests run on xUnit v3 and the Microsoft Testing Platform (`dotnet test` reads the runner from `global.json`); coverage uses `coverlet.MTP` through `build/coverage.sh`; VSTest runsettings no longer apply
- Retries use Polly v8 (`Polly.Core`) on every target
- Obsolete packages and `Microsoft.Azure.*` track-1 references are removed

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
