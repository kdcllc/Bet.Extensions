using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

using Microsoft.Extensions.FileProviders;

namespace Bet.Extensions.AzureStorage
{
    public class StorageDirectoryContents : IDirectoryContents
    {
        private readonly List<BlobHierarchyItem> _blobs = new List<BlobHierarchyItem>();
        private readonly BlobContainerClient _container;

        public StorageDirectoryContents(BlobContainerClient container, string prefix)
        {
            _container = container ?? throw new ArgumentNullException(nameof(container));

            var normalized = string.IsNullOrEmpty(prefix) ? string.Empty : prefix.TrimEnd('/') + "/";

            // the Pageable handles continuation tokens.
            _blobs.AddRange(container.GetBlobsByHierarchy(BlobTraits.None, BlobStates.None, "/", normalized));

            Exists = _blobs.Count > 0;
        }

        public bool Exists { get; set; }

        public IEnumerator<IFileInfo> GetEnumerator()
        {
            return _blobs.Select(blob => (IFileInfo)new StorageFileInfo(_container, blob)).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
