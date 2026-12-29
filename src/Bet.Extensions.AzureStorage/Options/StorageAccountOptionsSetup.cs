using System;
using System.Threading.Tasks;

using Azure;
using Azure.Core;
using Azure.Data.Tables;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bet.Extensions.AzureStorage.Options
{
    internal class StorageAccountOptionsSetup :
        IPostConfigureOptions<StorageAccountOptions>
    {
        private readonly ILogger<StorageAccountOptionsSetup> _logger;
        private readonly TokenCredential? _registeredCredential;

        public StorageAccountOptionsSetup(
            ILogger<StorageAccountOptionsSetup> logger,
            TokenCredential? registeredCredential = null)
        {
            _logger = logger;
            _registeredCredential = registeredCredential;
        }

        public void PostConfigure(string? name, StorageAccountOptions options)
        {
            if (options.Account == null)
            {
                options.Account = new Lazy<Task<StorageAccountClients>>(() => Task.FromResult(CreateClients(options)));
            }
        }

        internal StorageAccountClients CreateClients(StorageAccountOptions options)
        {
            if (!string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                _logger.LogInformation("[Azure Storage][Authentication] Using ConnectionString.");

                return new StorageAccountClients(
                    new BlobServiceClient(options.ConnectionString),
                    new QueueServiceClient(options.ConnectionString),
                    new TableServiceClient(options.ConnectionString));
            }

            if (!string.IsNullOrWhiteSpace(options.Token))
            {
                var (sas, host) = ParseSas(options.Token);

                var accountName = !string.IsNullOrWhiteSpace(options.Name) ? options.Name : host;
                if (accountName == null || accountName.Trim().Length == 0)
                {
                    throw new ArgumentException($"'{nameof(options.Name)}' must be set when a SAS token is used!");
                }

                _logger.LogInformation("[Azure Storage][Authentication] Name: {storageName}", accountName);
                _logger.LogInformation("[Azure Storage][Authentication] Using SAS Token.");

                var credential = new AzureSasCredential(sas);

                return new StorageAccountClients(
                    new BlobServiceClient(Endpoint(accountName, "blob", options), credential),
                    new QueueServiceClient(Endpoint(accountName, "queue", options), credential),
                    new TableServiceClient(Endpoint(accountName, "table", options), credential));
            }

            if (!string.IsNullOrWhiteSpace(options.Name))
            {
                var credential = ResolveCredential(options);

                _logger.LogInformation("[Azure Storage][Authentication] Name: {storageName}", options.Name);
                _logger.LogInformation("[Azure Storage][Authentication] Using Token Credential: {credential}.", credential.GetType().Name);

                return new StorageAccountClients(
                    new BlobServiceClient(Endpoint(options.Name, "blob", options), credential),
                    new QueueServiceClient(Endpoint(options.Name, "queue", options), credential),
                    new TableServiceClient(Endpoint(options.Name, "table", options), credential));
            }

            throw new ArgumentException($"One of the following must be set: '{nameof(options.ConnectionString)}' or '{nameof(options.Name)}'!");
        }

        internal TokenCredential ResolveCredential(StorageAccountOptions options)
        {
            if (options.Credential != null)
            {
                return options.Credential;
            }

            if (!string.IsNullOrWhiteSpace(options.ClientId))
            {
                return new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(options.ClientId));
            }

            return _registeredCredential ?? new DefaultAzureCredential();
        }

        private static Uri Endpoint(string accountName, string service, StorageAccountOptions options)
        {
            var suffix = string.IsNullOrWhiteSpace(options.EndpointSuffix) ? "core.windows.net" : options.EndpointSuffix;
            return new Uri($"https://{accountName}.{service}.{suffix}");
        }

        /// <summary>
        /// Accepts a SAS token ('?sv=...' or 'sv=...') or a SAS Uri ('https://account.blob.core.windows.net/?sv=...').
        /// </summary>
        private static (string Sas, string? AccountName) ParseSas(string token)
        {
            if (Uri.TryCreate(token, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            {
                var host = uri.Host;
                var dot = host.IndexOf('.');
                return (uri.Query.TrimStart('?'), dot > 0 ? host.Substring(0, dot) : host);
            }

            return (token.TrimStart('?'), null);
        }
    }
}
