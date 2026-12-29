using System;
using System.Threading;

using Azure;
using Azure.Extensions.AspNetCore.DataProtection.Blobs;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Specialized;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bet.Extensions.DataProtection.AzureStorage
{
    public class KeyManagementOptionsSetup : IPostConfigureOptions<KeyManagementOptions>
    {
        private readonly ILogger<KeyManagementOptionsSetup> _logger;
        private readonly IOptions<DataProtectionAzureStorageOptions> _dataProtectionOptions;

        public KeyManagementOptionsSetup(
            IOptions<DataProtectionAzureStorageOptions> dataProtectionOptions,
            ILogger<KeyManagementOptionsSetup> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _dataProtectionOptions = dataProtectionOptions ?? throw new ArgumentNullException(nameof(dataProtectionOptions));
        }

        public void PostConfigure(string? name, KeyManagementOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var settings = _dataProtectionOptions.Value;
            var blobClient = CreateBlobClient(settings, settings.ClientOptions);

            blobClient.GetParentBlobContainerClient().CreateIfNotExists(cancellationToken: CancellationToken.None);

            // AzureBlobXmlRepository is internal to the Azure package; resolve it through its public registration.
            var temp = new ServiceCollection();
            temp.AddDataProtection().PersistKeysToAzureBlobStorage(blobClient);
            using var provider = temp.BuildServiceProvider();
            options.XmlRepository = provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository;
        }

        private static bool IsConnectionString(string value)
        {
            return value.Contains("=") && (value.Contains("AccountName=") || value.Contains("UseDevelopmentStorage") || value.Contains("BlobEndpoint="));
        }

        private BlobClient CreateBlobClient(DataProtectionAzureStorageOptions options, BlobClientOptions? clientOptions = null)
        {
            if (!string.IsNullOrEmpty(options.ConnectionString)
                && IsConnectionString(options.ConnectionString))
            {
                _logger.LogInformation("[Azure Storage][DataProtection] Authenticating with ConnectionString.");
                return new BlobClient(options.ConnectionString, options.ContainerName, options.KeyBlobName, clientOptions);
            }

            if (!string.IsNullOrEmpty(options.Name))
            {
                var blobUri = new Uri($"https://{options.Name}.blob.core.windows.net/{options.ContainerName}/{options.KeyBlobName}");

                if (string.IsNullOrEmpty(options.Token))
                {
                    _logger.LogInformation("[Azure Storage][DataProtection] Authenticating with MSI Token.");
                    return new BlobClient(blobUri, options.Credential, clientOptions);
                }

                _logger.LogInformation("[Azure Storage][DataProtection] Authenticating with SAS Token.");
                return new BlobClient(blobUri, new AzureSasCredential(options.Token.TrimStart('?')), clientOptions);
            }

            throw new ArgumentException("One of the following must be set: 'ConnectionString' or 'Name'!");
        }
    }
}
