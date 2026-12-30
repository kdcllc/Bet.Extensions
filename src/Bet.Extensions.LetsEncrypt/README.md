# Bet.Extensions.LetsEncrypt

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.svg)](https://www.nuget.org/packages?q=Bet.Extensions.LetsEncrypt)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

The basic logic for Let's Encrypt SSL certificate generation.

## Paid help

Do you need help upgrading, integrating or running this library in production, such as issuing Let's Encrypt certificates with Azure DNS challenges? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[Buy Me a Coffee](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```csharp
    dotnet add package Bet.Extensions.LetsEncrypt
```

## Certificate binding (opt-in)

`AddDnsChallengeResponse` registers `IAppServiceCertificateBinder` (implemented by `ArmAppServiceCertificateBinder`) as an opt-in service. The library does not call it for you. Resolve it from the service provider and call `BindAsync` to upload a PFX certificate to an Azure App Service resource group and bind it (SNI SSL) to a host name.

```csharp
var binder = serviceProvider.GetRequiredService<IAppServiceCertificateBinder>();
await binder.BindAsync(authenticationOptions, resourceGroup, webAppName, hostName, pfxBytes, pfxPassword);
```

## Troubleshooting DNS Challenge Validation

### Querying TXT records

`nslookup` is the primary tool most people use to do DNS queries from Windows because it's installed by default and available on every Windows OS since basically forever.

```cmd
    C:\>nslookup -q=txt _acme-challenge.example.com.
```

**Don't forget the final `.` on the domain name.**

This is the basic command that will query your local DNS server. But it's usually wise to specifically query a public DNS resolver like Google (8.8.8.8) or CloudFlare (1.1.1.1) in case you're in a split-brain DNS environment. However, some businesses are starting to deploy firewalls that block outbound DNS requests like this. So make sure you are able to query a known good record before tearing your hair out troubleshooting the record you're having trouble with. Here's how to explicitly query an external resolver.

```cmd
    C:\>nslookup -q=txt _acme-challenge.example.com. 1.1.1.1
```

### Windows 10 flushing DNS

```cmd
    ipconfig /flushdns
```
