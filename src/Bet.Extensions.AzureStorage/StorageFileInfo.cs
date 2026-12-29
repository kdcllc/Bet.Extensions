using System;
using System.IO;

using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

using Microsoft.Extensions.FileProviders;

namespace Bet.Extensions.AzureStorage
{
    public class StorageFileInfo : IFileInfo
    {
        private readonly BlobClient? _blob;

        /// <summary>
        /// Initializes a new instance of the <see cref="StorageFileInfo"/> class for a blob reference.
        /// </summary>
        /// <param name="blob">The blob.</param>
        public StorageFileInfo(BlobClient blob)
        {
            _blob = blob ?? throw new ArgumentNullException(nameof(blob));

            var name = blob.Name ?? string.Empty;
            var slash = name.LastIndexOf('/');
            Name = slash >= 0 ? name.Substring(slash + 1) : name;

            Exists = blob.Exists().Value;
            if (Exists)
            {
                var properties = blob.GetProperties().Value;
                Length = properties.ContentLength;
                LastModified = properties.LastModified;
            }
            else
            {
                Length = -1;

                // IFileInfo.PhysicalPath docs say: Return null if the file is not directly accessible.
                PhysicalPath = null!;
            }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="StorageFileInfo"/> class for an item of a hierarchical listing.
        /// </summary>
        /// <param name="container">The container.</param>
        /// <param name="item">The blob or the virtual directory.</param>
        public StorageFileInfo(BlobContainerClient container, BlobHierarchyItem item)
        {
            if (container == null)
            {
                throw new ArgumentNullException(nameof(container));
            }

            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            Exists = true;

            if (item.IsPrefix)
            {
                IsDirectory = true;
                var prefix = item.Prefix.TrimEnd('/');
                var slash = prefix.LastIndexOf('/');
                Name = slash >= 0 ? prefix.Substring(slash + 1) : prefix;
                PhysicalPath = new Uri(container.Uri, item.Prefix).ToString();
            }
            else
            {
                _blob = container.GetBlobClient(item.Blob.Name);
                var slash = item.Blob.Name.LastIndexOf('/');
                Name = slash >= 0 ? item.Blob.Name.Substring(slash + 1) : item.Blob.Name;
                Length = item.Blob.Properties?.ContentLength ?? 0;
                LastModified = item.Blob.Properties?.LastModified ?? DateTimeOffset.MinValue;
            }
        }

        public bool Exists { get; }

        public long Length { get; }

        public string PhysicalPath { get; } = string.Empty;

        public string Name { get; } = string.Empty;

        public DateTimeOffset LastModified { get; }

        public bool IsDirectory { get; }

        public Stream CreateReadStream()
        {
            if (_blob == null)
            {
                throw new NullReferenceException($"{nameof(_blob)} wasn't created");
            }

            var stream = new MemoryStream();
            _blob.DownloadTo(stream);
            stream.Position = 0;
            return stream;
        }
    }
}
