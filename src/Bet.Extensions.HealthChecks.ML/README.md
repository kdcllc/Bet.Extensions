# Bet.Extensions.HealthChecks.ML

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.HealthChecks.ML.svg)](https://www.nuget.org/packages?q=Bet.Extensions.HealthChecks.ML)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

This goal of this repo is to create ML.NET `HealChecks` for Application Context. This is useful feature that makes the state of the Models to be checked.

## Paid help

Do you need help upgrading, integrating or running this library in production, such as checking the state of ML.NET models in production? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[Buy Me a Coffee](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```csharp
    dotnet add package Bet.Extensions.HealthChecks.ML
```

## Usage

For complete examples please refer to sample projects:

1. [`Bet.AspNetCore.Sample`](https://github.com/kdcllc/Bet.AspNetCore/tree/master/src/Bet.AspNetCore.Sample) - `AspNetCore` Web App with spam prediction models.
2. [`Bet.Hosting.Sample`](https://github.com/kdcllc/Bet.Extensions/tree/master/src/Bet.Hosting.Sample) - `DotNetCore` Worker based scheduled job for generating ML.NET Models.

In order for the healtheck to work please add `HealthCheck` configuration in `ConfigureServices`.

```csharp
  services.AddHealthChecks()
                .AddMemoryHealthCheck()
                .AddMachineLearningModelCheck<SpamInput, SpamPrediction>("spam_check")
                .AddMachineLearningModelCheck<SentimentIssue, SentimentPrediction>("sentiment_check")
                .AddSigtermCheck("sigterm_check")
                .AddLoggerPublisher(new List<string> { "sigterm_check" });
```
