using System;

using Azure.Storage.Blobs;

using Bet.Extensions.AzureStorage.Options;

using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace Bet.Extensions.AzureStorage
{
    public class StorageFileProvider : IFileProvider
    {
        private readonly BlobContainerClient _container;

        public StorageFileProvider(StorageAccountOptions options, string containerName)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.Account == null)
            {
                throw new ArgumentException($"{nameof(options.Account)} wasn't created", nameof(options));
            }

            var account = options.Account.Value.GetAwaiter().GetResult();

            _container = account.GetBlobContainerClient(containerName);
        }

        public StorageFileProvider(BlobContainerClient container)
        {
            _container = container ?? throw new ArgumentNullException(nameof(container));
        }

        public IDirectoryContents GetDirectoryContents(string subpath)
        {
            return new StorageDirectoryContents(_container, subpath.TrimStart('/').TrimEnd('/'));
        }

        public IFileInfo GetFileInfo(string subpath)
        {
            var blob = _container.GetBlobClient(subpath.TrimStart('/').TrimEnd('/'));
            return new StorageFileInfo(blob);
        }

        public IChangeToken Watch(string filter)
        {
            return NullChangeToken.Singleton;
        }
    }
}
