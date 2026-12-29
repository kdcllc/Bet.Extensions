using System;
using System.Threading.Tasks;

using Azure.Core;
using Azure.Core.Pipeline;

namespace Bet.Extensions.AzureStorage.Options
{
    /// <summary>
    /// Azure Storage Account based on configurations.
    /// </summary>
    public class StorageAccountOptions
    {
        /// <summary>
        /// Azure Storage Connection String.
        /// </summary>
        public string ConnectionString { get; set; } = string.Empty;

        /// <summary>
        /// Name of the Storage Account. Used with a SAS <see cref="Token"/> or with a <see cref="TokenCredential"/>
        /// (managed identity). This is enabled only if ConnectionString is empty or null.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// SAS Token or SAS Uri used with Name of the Storage Account.
        /// </summary>
        public string Token { get; set; } = string.Empty;

        /// <summary>
        /// The optional client id of the user assigned managed identity. Used only with <see cref="Name"/>.
        /// </summary>
        public string ClientId { get; set; } = string.Empty;

        /// <summary>
        /// The endpoint suffix of the storage account. The default is 'core.windows.net'.
        /// </summary>
        public string EndpointSuffix { get; set; } = "core.windows.net";

        /// <summary>
        /// Optional <see cref="TokenCredential"/> to be used with <see cref="Name"/>.
        /// If not set the credential registered in DI or <c>DefaultAzureCredential</c> is used.
        /// </summary>
        public TokenCredential? Credential { get; set; }

        /// <summary>
        /// Returns <see cref="StorageAccountClients"/> instance based on configurations provided.
        /// </summary>
        public Lazy<Task<StorageAccountClients>>? Account { get; set; }

        /// <summary>
        /// Container taken from a container-scoped SAS Uri; used when no container name is configured.
        /// </summary>
        internal string? SasContainerName { get; set; }

        /// <summary>
        /// Test seam: replaces the HTTP transport of the created clients.
        /// </summary>
        internal HttpPipelineTransport? Transport { get; set; }
    }
}
