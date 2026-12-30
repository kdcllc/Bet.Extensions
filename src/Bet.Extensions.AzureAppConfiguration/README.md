# Bet.Extensions.AzureAppConfiguration

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.AzureAppConfiguration.svg)](https://www.nuget.org/packages?q=Bet.Extensions.AzureAppConfiguration)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

The purpose of this project is to provide with extension method to access Azure AppConfiguration and FeatureManagement for the application.

## Paid help

Do you need help upgrading, integrating or running this library in production, such as moving Azure App Configuration and feature flags to a managed identity? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[Buy Me a Coffee](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```csharp
    dotnet add package Bet.Extensions.AzureAppConfiguration
```

## Usage

Use a managed identity for the Azure App Configuration endpoint in Azure. For local development authenticate locally with `DefaultAzureCredential` (`az login`, Visual Studio, or the `AZURE_TENANT_ID`, `AZURE_CLIENT_ID` and `AZURE_CLIENT_SECRET` environment variables). In Azure Cloud the managed identity is used.
