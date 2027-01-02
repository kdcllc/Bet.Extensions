# Bet.Extensions.AzureStorage

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Bet.Extensions/master/LICENSE)
[![Publish CI/CD](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/Bet.Extensions/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/Bet.Extensions.AzureStorage.svg)](https://www.nuget.org/packages?q=Bet.Extensions.AzureStorage)

> The second letter in the Hebrew alphabet is the ב bet/beit. Its meaning is "house". In the ancient pictographic Hebrew it was a symbol resembling a tent on a landscape.

## Summary

The purpose of this repo is create an extension to Azure Storage Libraries and support MSI identity or token authentication.

This library contains collection of Azure Storage functionality.

- It provides with a configurable model that centralizes creation of the Azure SDK v12 clients (`BlobServiceClient`, `QueueServiceClient`, `TableServiceClient`) per configuration.
- It allows configuration of AspNetCore Static File options to use Azure Storage Blob Container.

Sample App requires [Azure storage emulator for development](https://docs.microsoft.com/en-us/azure/storage/common/storage-use-emulator)

## Paid help

Do you need help upgrading, integrating or running this library in production, such as moving Blob, Queue or Table code to the track-2 Azure SDK clients and Azure.Identity? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Contact King David Consulting LLC](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=bet.extensions) or read [SUPPORT.md](https://github.com/kdcllc/Bet.Extensions/blob/master/SUPPORT.md).

[Buy Me a Coffee](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```csharp
    dotnet add package Bet.Extensions.AzureStorage
```

## Usage

### `StorageAccountOptions` class enables configuration of the storage account clients (`StorageAccountClients`)

Azure Storage Account can be created with the following configurations settings:

1. MSI / token authentication: specify the Azure Storage account name. A `TokenCredential` registered in DI is used when present;
   `ClientId` selects a user assigned managed identity; otherwise `DefaultAzureCredential` is used.

```json
 "AzureStorage": {
    "DefaultAccount": {
      "Name": "storageName",
      "ClientId": "",
      "EndpointSuffix": "core.windows.net"
    }
  }
```

2. SAS Token (or SAS Uri) Authentication

```json
 "AzureStorage": {
    "DefaultAccount": {
      "Name": "storageName",
      "Token":  "tokenValue",
      "ConnectionString": ""
    }
  }
```

3. ConnectionString

```json
 "AzureStorage": {
    "DefaultAccount": {
      "ConnectionString": "full-connection-string"
    }
  }
```

### Azure Managed Identities support

By default the following roles are not assigned:

- Storage Blob Data Contributor
- Storage Queue Data Contributor

### How `StorageBlob` stores and reads values

- `AddAsync` with an `object` stores a simple value (for example a string, number, enum, `Guid`, `TimeSpan`, `DateTime` or `DateTimeOffset`) as its text with content type `text/plain`; any other object is serialized as JSON with `application/json`.
- `DateTimeOffset` is written in the invariant "O" format; other simple values use their `ToString()` text, so numbers and dates follow the current culture.
- `GetAsync<T>` parses the text back for a simple `T` (including `Nullable<T>`) in the current culture, and deserializes JSON for any other `T`. Blank content returns `default`.
- Enums are stored by name. The legacy numeric form, optionally quoted, is still accepted on read.

### AspNetCore StaticFilesOptions as Azure Storage Blob Container

1. Make sure that default configuration exists for the storage account.
   In the below configuration MSI authentication will be used to connect to the container.
   As you can see no need to provide secure SAS token.

```json
 "AzureStorage": {
    "DefaultAccount": {
      "Name": "teststorage"
    }
  }
```

2. Create `UploadsProviderOptions` class

```csharp
    public class UploadsProviderOptions : StorageFileProviderOptions
    {
    }

```

3. Configure the Azure Blob Container

```json
  "StorageFileProviders": {
    "UploadsProviderOptions": {
      "RequestPath": "/uploads",
      "ContainerName": "uploads",
      "EnableDirectoryBrowsing": true
    }
  }
```

4. Add Service registration

```csharp
    services.AddAzureStorageAccount()
            .AddAzureStorageForStaticFiles<UploadsProviderOptions>();
```

`AddAzureStorageForStaticFiles<TOptions>` only binds the `StorageFileProviderOptions` (container, request path); create a `StorageFileProvider` (from a `BlobContainerClient` or `StorageAccountOptions` + container name) and pass it to `UseStaticFiles` yourself; the package does not register it.

## Resources

- [Services that support managed identities for Azure resources](https://docs.microsoft.com/en-us/azure/active-directory/managed-identities-azure-resources/services-support-managed-identities#azure-storage-blobs-and-queues)

- [Authenticate access to blobs and queues with Azure Active Directory and managed identities for Azure Resources](https://docs.microsoft.com/en-us/azure/storage/common/storage-auth-aad-msi)

### Migration from 4.x (Azure SDK v12)

- `CloudBlockBlob`/`CloudBlobContainer` -> `BlobClient`/`BlobContainerClient`; `CloudQueue`/`CloudQueueMessage` -> `QueueClient`/`QueueMessage` (send with `BinaryData`);
  `CloudTable`/`TableQuery<T>` -> `TableClient` + `Expression<Func<T,bool>>` or OData filter strings (`ITableEntity` entities).
- `StorageAccountOptions.CloudStorageAccount` -> `StorageAccountOptions.Account` (`StorageAccountClients`, virtual members for mocking).
- `StorageBlobOptions.PublicAccessType` is now `Azure.Storage.Blobs.Models.PublicAccessType` and is applied when the container is created.
