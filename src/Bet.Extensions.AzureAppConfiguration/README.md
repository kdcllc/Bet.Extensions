# Bet.Extensions.AzureAppConfiguration

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.AzureAppConfiguration.svg)](https://www.nuget.org/packages?q=Bet.Extensions.AzureAppConfiguration)
![Nuget](https://img.shields.io/nuget/dt/Bet.Extensions.AzureAppConfiguration)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

The purpose of this project is to provide with extension method to access Azure AppConfiguration and FeatureManagement for the application.

[![buymeacoffee](https://www.buymeacoffee.com/assets/img/custom_images/orange_img.png)](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```csharp
    dotnet add package Bet.Extensions.AzureAppConfiguration
```

## Usage

For best practices Microsoft Managed Identity must be used for Endpoint to Azure App Configuration which in turn doesn't work with local development for this reason, authenticate locally with `DefaultAzureCredential` (`az login`, Visual Studio, or the `AZURE_TENANT_ID`, `AZURE_CLIENT_ID` and `AZURE_CLIENT_SECRET` environment variables). In Azure Cloud the managed identity is used.

The optional [`AppAuthentication`](https://github.com/kdcllc/AppAuthentication) dotnet cli tool can still be used on the local development machine:

```bash

    # install the tool
    dotnet tool install --global appauthentication

    # run this first before opening vs.net or vscode;
    # this it will create proper environments for you.
    appauthentication run -l --verbose:debug
```
