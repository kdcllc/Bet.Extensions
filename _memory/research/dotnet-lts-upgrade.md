---
title: "Upgrade Bet.Extensions to .NET 10 LTS"
topic: dotnet-lts-upgrade
date: 2026-12-29
status: shipped
recheck_by: 2027-06-30
shipped_in: [5.0.0]
goals: [dotnet10-upgrade]
supersedes: []
memory: [20261229T212123Z-84aa55d5]
---

# Upgrade Bet.Extensions to .NET 10 LTS

## Question

Which stable .NET to target and what it takes to move the 17-library suite (netstandard2.0/2.1,
net6.0 sample/tests, track-1 Azure SDKs, xUnit v2, Moq) onto it without losing consumer reach.

## Load-bearing conclusions

- .NET 10 is the current LTS (GA 2025-11-11, EOL 2028-11-14); .NET 11 is STS with the same EOL;
  .NET 8/9 went out of support 2026-11-10.
- Libraries: `netstandard2.0;net10.0`; sample and tests: `net10.0`. Microsoft.Extensions.* 10.x
  still ships `netstandard2.0`.
- Every track-1 Azure SDK in use is deprecated with a named replacement (Storage → Azure.Storage.*,
  Cosmos.Table → Azure.Data.Tables, KeyVault + config provider → Azure.Security.KeyVault.Secrets +
  Azure.Extensions.AspNetCore.Configuration.Secrets, AppAuthentication → Azure.Identity,
  DataProtection → Azure.Extensions.AspNetCore.DataProtection.Blobs/Keys, Management.Fluent →
  Azure.ResourceManager.*). Azure.Identity goes first: everything consumes `TokenCredential`.
- Key Vault prefix filtering and reload interval map 1:1 (subclass `KeyVaultSecretManager`,
  `AzureKeyVaultConfigurationOptions.ReloadInterval`).
- This is a major release (5.0.0): exception and auth types change.
- Serilog AI / AzureAnalytics sinks are tied to the classic AI SDK v2; Microsoft's direction is
  the Azure Monitor OpenTelemetry Distro.
- xUnit v2 is legacy; xUnit v3 (4.0.x) runs on Microsoft Testing Platform (`global.json`
  `test.runner`); coverage then needs an MTP-compatible collector, not `coverlet.collector`.
- CI (GitHub Actions + GitVersion + NuGet trusted publishing) already exists; it only needs the
  .NET 10 SDK and a major-version bump mechanism.

## Per-question findings

Confidence: **high** = documented by an official source · **medium** = several
independent sources agree · **low** = inferred or single community source.

### Q1: Current LTS
.NET 10, EOL 2028-11-14 [1] — confidence: high (matches Microsoft cadence).

### Q2: TFM strategy
`netstandard2.0;net10.0` for libraries; net8.0 is EOL so `net8.0;net10.0` is rejected [6][7] —
confidence: high. Constraint: no default-interface / static-abstract members on netstandard2.0.

### Q3: Azure SDK migrations
Table in `_memory/work/research/dotnet-lts-upgrade/report.md` Q3; effort L for Storage/Tables,
M for Key Vault/Identity/ResourceManager, S for DataProtection [20][28] — confidence: high.

### Q4: Package versions
ML.NET 6.0.0, Serilog 4.4.2, CsvHelper 34.1 (312 breaking changes; 33.1 fallback), Certes 4.1.0
(single maintainer), Newtonsoft 13.0.4, Polly v8 via Microsoft.Extensions.Http.Resilience (no
netstandard2.0 asset) — confidence: low-medium; re-pin from nuget.org.

### Q5: Tests
xunit.v3 4.0.x on MTP v2; Moq post-4.20.2 safe, NSubstitute optional; coverage collector must
change under MTP — confidence: medium.

### Q6: Build/CI
Central Package Management (`Directory.Packages.props`), `global.json` with rollForward, SourceLink,
deterministic, `EnablePackageValidation` against the last 4.x baseline [64] — confidence: high.

### Q7: Language
Fixed `LangVersion` (not `preview`); nullable enable is binary-compatible, source-affecting;
.NET analyzers on — confidence: high.

### Q8: Order
Infra (CPM, global.json) → TFM + M.E.* 10.x → Azure.Identity → Azure SDKs package by package →
Logging/ML/Polly → tests — confidence: medium (reasoned, not documented).

## Decisions

- **Adopted (2026-12-29, Phase 3 with user):** libraries `netstandard2.0;net10.0`, sample/tests
  `net10.0`; one goal shipping 5.0.0; full track-1 → track-2 Azure migration; telemetry moves to
  OpenTelemetry now (Serilog.Sinks.OpenTelemetry + Azure Monitor exporter); xUnit v3 on MTP, keep
  Moq (bump past 4.20.2), adapt `build/coverage.sh` to an MTP collector; nullable enabled
  suite-wide; Polly.Core v8 on both TFMs, Http.Resilience only under `net10.0`; CsvHelper 34.1;
  branch `feature/dotnet10-upgrade`, Phase 6 + QA + Phase 7 PR (approval-gated).
- **Rejected:** `net8.0;net10.0` (net8 EOL); `net10.0`-only (drops reach); two-goal split (user chose one goal); NSubstitute rewrite (token cost); AppVeyor guidance (already on GitHub Actions).

## Open questions

- See `_memory/work/research/dotnet-lts-upgrade/review.md` § Open questions (TFM, scope split,
  telemetry, test stack, nullable, Testing TFMs, Polly netstandard2.0).
- netstandard2.0 availability of each Azure.* package at the pinned version.

## Sources

1. [.NET releases and support](https://dotnet.microsoft.com/platform/support/policy/dotnet-core) — Microsoft, via report [1]
6. [.NET Standard overview](https://learn.microsoft.com/en-us/dotnet/standard/net-standard) — Microsoft
7. [Cross-platform targeting](https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/cross-platform-targeting) — Microsoft
20. [Azure SDK Releases (Deprecated)](https://azure.github.io/azure-sdk/releases/deprecated/index.html) — Azure SDK team
28. [Storage V12 migration guide](https://github.com/Azure/azure-sdk-for-net/blob/main/sdk/storage/Azure.Storage.Blobs/AzureStorageNetMigrationV12.md) — Azure SDK team
64. [Baseline Package Validator](https://learn.microsoft.com/en-us/dotnet/fundamentals/apicompat/package-validation/baseline-version-validator) — Microsoft

Full source list: `_memory/work/research/dotnet-lts-upgrade/report.md` § Sources (scratch, 69 entries).
