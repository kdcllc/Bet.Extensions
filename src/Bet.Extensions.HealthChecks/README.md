# Bet.Extensions.HealthChecks

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.HealthChecks.svg)](https://www.nuget.org/packages?q=Bet.Extensions.HealthChecks)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

The collection of the HealthChecks functionality for `IHost` that can be used within the `Worker` in Kubernetes.

## Paid help

Do you need help upgrading, integrating or running this library in production, such as adding Kubernetes health checks to a worker service? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[Buy Me a Coffee](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```csharp
    dotnet add package Bet.Extensions.HealthChecks
```

## Usage

1. Add `HealthCheck` configuration in `ConfigureServices`.

```csharp

    services.AddHealthChecks()
        // validates ssl certificate
        .AddSslCertificateCheck("localhost", "https://localhost:5001")
        .AddSslCertificateCheck("kdcllc", "https://kingdavidconsulting.com")
        // Checks specific url
        .AddUriHealthCheck("200_check", builder =>
        {
            builder.Add(option =>
            {
                option.AddUri("https://httpstat.us/200")
                        .UseExpectedHttpCode(HttpStatusCode.OK);
            });

            builder.Add(option =>
            {
                option.AddUri("https://httpstat.us/203")
                        .UseExpectedHttpCode(HttpStatusCode.NonAuthoritativeInformation);
            });
        })
        .AddUriHealthCheck("ms_check", uriOptions: (options) =>
        {
            options.AddUri("https://httpstat.us/503").UseExpectedHttpCode(503);
        })
        // used with kubernetes
        .AddSigtermCheck("Sigterm_shutdown_check")
        .AddSocketListener(8080);
```

The socket listener started by `AddSocketListener` opens on the first Healthy report. It stops while health is not Healthy, restarts on the next Healthy report, and is disposed with the host.

Retry and timeout resilience for a health check `HttpClient` (Polly v8 on both targets):

```csharp
    services.AddHttpClient("health").AddHealthCheckResilience(retryCount: 2, attemptTimeout: TimeSpan.FromSeconds(10));
```

## Helm configuration for Kubernetes

```yaml
spec:
  containers:
    - name: { { .Chart.Name } }
      image: "{{ .Values.image.repository }}:{{ .Values.image.tag }}"
      imagePullPolicy: { { .Values.image.pullPolicy } }
      ports:
        - name: health
          containerPort: 8080
          protocol: TCP
      livenessProbe:
        tcpSocket:
          path: /
          port: health
      readinessProbe:
        tcpSocket:
          path: /
          port: health
```
