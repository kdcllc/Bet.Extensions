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
                if (string.IsNullOrWhiteSpace(options.SasContainerName) && !string.IsNullOrWhiteSpace(options.Token))
                {
                    options.SasContainerName = ParseSas(options.Token).Container;
                }

                options.Account = new Lazy<Task<StorageAccountClients>>(() => Task.FromResult(CreateClients(options)));
            }
        }

        /// <summary>
        /// Accepts a SAS token ('?sv=...' or 'sv=...') or a SAS Uri ('https://account.blob.core.windows.net/?sv=...').
        /// The SAS Uri keeps its own endpoint (Azurite, sovereign clouds); a container path
        /// ('https://account.blob.core.windows.net/certs?sv=...') is stripped from the endpoint and returned as the container.
        /// </summary>
        internal static (string Sas, Uri? Endpoint, string? Container) ParseSas(string token)
        {
            if (Uri.TryCreate(token, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            {
                // Azurite / IP / localhost endpoints are path-style: '/account[/container]'.
                var segments = uri.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                var pathStyle = uri.Host.IndexOf(".blob.", StringComparison.OrdinalIgnoreCase) < 0;
                var skip = pathStyle ? 1 : 0;
                var builder = new UriBuilder(uri.Scheme, uri.Host, uri.Port);
                if (skip == 1 && segments.Length > 0)
                {
                    builder.Path = "/" + segments[0];
                }

                var container = segments.Length > skip ? Uri.UnescapeDataString(segments[skip]) : null;
                return (uri.Query.TrimStart('?'), builder.Uri, container);
            }

            return (token.TrimStart('?'), null, null);
        }

        internal StorageAccountClients CreateClients(StorageAccountOptions options)
        {
            var blobOptions = new BlobClientOptions();
            var queueOptions = new QueueClientOptions();
            var tableOptions = new TableClientOptions();
            if (options.Transport != null)
            {
                blobOptions.Transport = options.Transport;
                queueOptions.Transport = options.Transport;
                tableOptions.Transport = options.Transport;
            }

            if (!string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                _logger.LogInformation("[Azure Storage][Authentication] Using ConnectionString.");

                return new StorageAccountClients(
                    new BlobServiceClient(options.ConnectionString, blobOptions),
                    new QueueServiceClient(options.ConnectionString, queueOptions),
                    new TableServiceClient(options.ConnectionString, tableOptions));
            }

            if (!string.IsNullOrWhiteSpace(options.Token))
            {
                var (sas, sasUri, _) = ParseSas(options.Token);

                var accountName = !string.IsNullOrWhiteSpace(options.Name) ? options.Name : AccountNameOf(sasUri);
                if (accountName == null || accountName.Trim().Length == 0)
                {
                    throw new ArgumentException($"'{nameof(options.Name)}' must be set when a SAS token is used!");
                }

                _logger.LogInformation("[Azure Storage][Authentication] Name: {storageName}", accountName);
                _logger.LogInformation("[Azure Storage][Authentication] Using SAS Token.");

                var credential = new AzureSasCredential(sas);

                return new StorageAccountClients(
                    new BlobServiceClient(sasUri != null ? sasUri : Endpoint(accountName, "blob", options), credential, blobOptions),
                    new QueueServiceClient(SasEndpoint(sasUri, "queue") ?? Endpoint(accountName, "queue", options), credential, queueOptions),
                    new TableServiceClient(SasEndpoint(sasUri, "table") ?? Endpoint(accountName, "table", options), credential, tableOptions));
            }

            if (!string.IsNullOrWhiteSpace(options.Name))
            {
                var credential = ResolveCredential(options);

                _logger.LogInformation("[Azure Storage][Authentication] Name: {storageName}", options.Name);
                _logger.LogInformation("[Azure Storage][Authentication] Using Token Credential: {credential}.", credential.GetType().Name);

                return new StorageAccountClients(
                    new BlobServiceClient(Endpoint(options.Name, "blob", options), credential, blobOptions),
                    new QueueServiceClient(Endpoint(options.Name, "queue", options), credential, queueOptions),
                    new TableServiceClient(Endpoint(options.Name, "table", options), credential, tableOptions));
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

        private static string? AccountNameOf(Uri? uri)
        {
            if (uri == null)
            {
                return null;
            }

            var dot = uri.Host.IndexOf('.');
            return dot > 0 ? uri.Host.Substring(0, dot) : uri.Host;
        }

        // The queue and table endpoints are derived from a '<account>.blob.<suffix>' SAS Uri; null when not derivable.
        private static Uri? SasEndpoint(Uri? sasUri, string service)
        {
            if (sasUri == null || sasUri.Host.IndexOf(".blob.", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return null;
            }

            var host = sasUri.Host.Replace(".blob.", "." + service + ".");
            return new UriBuilder(sasUri.Scheme, host, sasUri.Port).Uri;
        }
    }
}
