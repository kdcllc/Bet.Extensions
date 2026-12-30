# Bet.Extensions.Options

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.Options.svg)](https://www.nuget.org/packages?q=Bet.Extensions.Options)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

The collection of the functionality for Options Validations that can be utilized for AspNetCore or GenericHost.

## Paid help

Do you need help upgrading, integrating or running this library in production, such as validating options when they are bound? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[Buy Me a Coffee](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```bash
    dotnet add package Bet.Extensions.Options
```

## Usage

1. Validation of object on `Bind`; simply add this package to your application and use `Bind` validation extensions methods

```csharp
    var options = config.Bind<MyOptionsWithDatatAnnotations>(options);
```

2. Registering Options with `IOptionsMonitor`

```csharp
    builder.Services.AddChangeTokenOptions<AcmeAccountOptions>(
        section,
                options.NamedOption = builder.Name;
                options.Configured = true;
            });
```
