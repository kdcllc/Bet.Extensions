# Bet.Extensions.ML.Azure

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.ML.Azure.svg)](https://www.nuget.org/packages?q=Bet.Extensions.ML.Azure)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

This goal of this repo is to add support for Azure Blob Storage for ML.NET library.
It allows for monitoring of the models in Azure Storage and triggers the reload if a new model has been uploaded.
In the scenarios when ML.NET model generation is being generated out of process it is helpful to get notification to the consuming application about the need to reload the Model.

## Paid help

Do you need help upgrading, integrating or running this library in production, such as reloading ML.NET models from Azure Blob Storage? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[Buy Me a Coffee](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```csharp
    dotnet add package Bet.Extensions.ML.Azure
```

## Usage

For complete examples please refer to sample projects:

1. [`Bet.AspNetCore.Sample`](https://github.com/kdcllc/Bet.AspNetCore/tree/master/src/Bet.AspNetCore.Sample) - `AspNetCore` Web App with spam prediction models.
2. [`Bet.Hosting.Sample`](https://github.com/kdcllc/Bet.Extensions/tree/master/src/Bet.Hosting.Sample) - `DotNetCore` Worker based scheduled job for generating ML.NET Models.
