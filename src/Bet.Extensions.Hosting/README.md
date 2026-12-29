# Bet.Extensions.Hosting

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.Hosting.svg)](https://www.nuget.org/packages?q=Bet.Extensions.Hosting)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

The collection of the IHost related functionality used with GenericHost.

## Paid help

Do you need help upgrading, integrating or running this library in production, such as validating configuration when a host starts? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[Buy Me a Coffee](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```bash
    dotnet add package Bet.Extensions.Hosting
    dotnet add package Bet.Extensions.Options
```

## Usage

### Configuration Validations for `IHost`

[Usage Bet.Extensions.Options](https://github.com/kdcllc/Bet.Extensions/blob/master/src/Bet.Extensions.Options/README.md).

To enable validation use `UseOptionValidation` in `Program.cs`

```csharp
        var host = new HostBuilder()
                .UseOptionValidation().Build();
```

Usage of `ConfigureWithDataAnnotationsValidation` or `ConfigureWithValidation` the same as in `IWebHost`

### `IHostStartupFilter`

To enable registration of other services on the start up use `UseStartupFilters` in `Program.cs`

By implementing and registering this interface with DI it is possible to trigger startup jobs for `IHost`.

### `ITimedHostedService`

The simple implementation of the service that must be run at an interval specified.

1. Add `MyHostedService` to the DI.

```csharp
    services.AddTimedHostedService(
        "MachineLearningService",
        options =>
        {
            options.Interval = TimeSpan.FromMinutes(30);

            options.FailMode = FailMode.LogAndRetry;
            options.RetryInterval = TimeSpan.FromSeconds(30);

            options.TaskToExecuteAsync = async (sp, cancellationToken) =>
            {
                var job = sp.GetRequiredService<IModelCreationService>();
                var logger = sp.GetRequiredService<ILogger<TimedHostedService>>();

                try
                {
                    await job.BuildModelsAsync(cancellationToken);
                }
                catch (Exception ex)
                {
                    logger.LogError("{serviceName} failed with exception: {message}", nameof(TimedHostedService), ex.Message);
                }
            };
        });
```
