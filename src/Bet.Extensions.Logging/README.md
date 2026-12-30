# Bet.Extensions.Logging

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.Logging.svg)](https://www.nuget.org/packages?q=Bet.Extensions.Logging)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

This project extends logging functionality.

## Paid help

Do you need help upgrading, integrating or running this library in production, such as tracing where configuration values are loaded from? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[Buy Me a Coffee](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```csharp
    dotnet add package Bet.Extensions.Logging
```

## Usage

Sometimes we need to have tracing information enable to see where the configuration details are loaded from.

```csharp

    new HostBuilder()
          .ConfigureAppConfiguration((context, configBuilder) =>
          {
               configBuilder.Build().DebugConfigurations();
          }
```

`DebugConfigurations()` prints every configuration key and masks all values as `***`.

To show the values of non-secret keys, pass an allow-list of key patterns. Patterns are case-insensitive and `*` matches any characters. When the list is `null` or empty, every value is masked.

```csharp
    var allowList = new[] { "Logging:LogLevel:*", "ASPNETCORE_ENVIRONMENT" };

    // logs the keys and shows values only for keys that match the allow-list
    configBuilder.Build().DebugConfigurations(allowList);

    // returns the same listing as a string
    var view = configBuilder.Build().GetMaskedDebugView(allowList);
```

`DebugConfigurationsWithSerilog(allowList)` accepts the same allow-list.

### OpenTelemetry / Azure Monitor

The Application Insights and Azure Log Analytics Serilog sinks were removed. Use the options-driven OpenTelemetry sink:

```csharp
    new LoggerConfiguration().AddOpenTelemetry(configuration);
```

```json
{
  "OpenTelemetry": {
    "ConnectionString": "InstrumentationKey=...;IngestionEndpoint=...",
    "OtlpEndpoint": "http://localhost:4317"
  }
}
```

Both settings are optional; when neither is set the call is a no-op.
