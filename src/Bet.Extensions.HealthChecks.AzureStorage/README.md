# Bet.Extensions.HealthChecks.AzureStorage

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.HealthChecks.AzureStorage.svg)](https://www.nuget.org/packages?q=Bet.Extensions.HealthChecks.AzureStorage)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

The healthcheck for Azure Storage with Azure managed identity (`Azure.Identity` `TokenCredential`).

## Paid help

Do you need help upgrading, integrating or running this library in production, such as checking Azure Storage health with a managed identity? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[Buy Me a Coffee](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```bash
    dotnet add package Bet.Extensions.HealthChecks.AzureStorage
```

## Usage

1. Add `HealthCheck` configuration in `ConfigureServices`.

```csharp
  services.AddHealthChecks()
                .AddMemoryHealthCheck()
                .AddMachineLearningModelCheck<SpamInput, SpamPrediction>("spam_check")
                .AddMachineLearningModelCheck<SentimentIssue, SentimentPrediction>("sentiment_check")
                .AddSigtermCheck("sigterm_check")
                .AddLoggerPublisher(new List<string> { "sigterm_check" });
```
