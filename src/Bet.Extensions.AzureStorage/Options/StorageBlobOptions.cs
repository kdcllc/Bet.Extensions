using Azure.Storage.Blobs.Models;

namespace Bet.Extensions.AzureStorage.Options
{
    public class StorageBlobOptions : StorageOptionsBase
    {
        /// <summary>
        /// Azure Storage Blob Container Name.
        /// </summary>
        public string ContainerName { get; set; } = string.Empty;

        /// <summary>
        /// If container doesn't exist it will be created with this permission. The default value is 'None'.
        ///
        /// None: No public access. Only the account owner can read resources in this container.
        /// BlobContainer: Container-level public access. Anonymous clients can read container and blob data.
        /// Blob: Blob-level public access. Anonymous clients can read blob data within this container, but not container data.
        /// </summary>
        public PublicAccessType PublicAccessType { get; set; } = PublicAccessType.None;
    }
}
