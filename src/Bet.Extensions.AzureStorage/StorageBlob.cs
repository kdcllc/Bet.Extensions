using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;

using Bet.Extensions.AzureStorage.Options;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Newtonsoft.Json;

namespace Bet.Extensions.AzureStorage
{
    public sealed class StorageBlob<TOptions> : IStorageBlob<TOptions>
        where TOptions : StorageBlobOptions
    {
        private readonly IOptionsMonitor<TOptions> _storageBlobOptionsMonitor;
        private readonly IOptionsFactory<StorageAccountOptions> _storageAccountOptionsFactory;

        private readonly ILogger<StorageBlob<TOptions>> _logger;
        private readonly ConcurrentDictionary<string, Lazy<Task<BlobContainerClient>>> _namedContainers = new ConcurrentDictionary<string, Lazy<Task<BlobContainerClient>>>();

        /// <summary>
        /// Initializes a new instance of the <see cref="StorageBlob{TOptions}"/> class.
        /// </summary>
        /// <param name="storageBlobOptionsMonitor"></param>
        /// <param name="storageAccountOptionsFactory"></param>
        /// <param name="logger"></param>
        public StorageBlob(
            IOptionsMonitor<TOptions> storageBlobOptionsMonitor,
            IOptionsFactory<StorageAccountOptions> storageAccountOptionsFactory,
            ILogger<StorageBlob<TOptions>> logger)
        {
            _storageBlobOptionsMonitor = storageBlobOptionsMonitor ?? throw new ArgumentNullException(nameof(storageBlobOptionsMonitor));
            _storageAccountOptionsFactory = storageAccountOptionsFactory ?? throw new ArgumentNullException(nameof(storageAccountOptionsFactory));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <inheritdoc />
        public async Task<IEnumerable<BlobItem>> GetAllAsync(
            string named,
            string prefix = "",
            CancellationToken cancellationToken = default)
        {
            var result = new List<BlobItem>();

            var container = await GetNamedContainer(named, cancellationToken).Value;

            await foreach (var item in container.GetBlobsAsync(BlobTraits.None, BlobStates.None, prefix ?? string.Empty, cancellationToken))
            {
                result.Add(item);
            }

            return result;
        }

        /// <inheritdoc />
        public Task<IEnumerable<BlobItem>> GetAllAsync(
            string prefix = "",
            CancellationToken cancellationToken = default)
        {
            return GetAllAsync(string.Empty, prefix, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<byte[]?> GetBytesAsync(
            string named,
            string blobName,
            CancellationToken cancellationToken = default)
        {
            var stream = await GetAsync(named, blobName, cancellationToken);
            if (stream == null)
            {
                return null;
            }

            return await stream.ToByteArrayAsync();
        }

        /// <inheritdoc />
        public Task<byte[]?> GetBytesAsync(
            string blobName,
            CancellationToken cancellationToken = default)
        {
            return GetBytesAsync(string.Empty, blobName, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<Stream?> GetAsync(
            string named,
            string blobName,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(blobName))
            {
                throw new ArgumentException(nameof(blobName));
            }

            var container = await GetNamedContainer(named, cancellationToken).Value;

            var blob = container.GetBlobClient(blobName);
            if (!(await blob.ExistsAsync(cancellationToken)).Value)
            {
                return null;
            }

            var stream = new MemoryStream();

            try
            {
                await blob.DownloadToAsync(stream, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.ToString());
            }

            stream.Seek(0, SeekOrigin.Begin);

            return stream;
        }

        /// <inheritdoc />
        public Task<Stream?> GetAsync(
            string blobName,
            CancellationToken cancellationToken = default)
        {
            return GetAsync(string.Empty, blobName, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<BlobClient?> GetBlobAsync(
            string named,
            string blobName,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(blobName))
            {
                throw new ArgumentException(nameof(blobName));
            }

            var container = await GetNamedContainer(named, cancellationToken).Value;

            return container.GetBlobClient(blobName);
        }

        /// <inheritdoc />
        public Task<BlobClient?> GetBlobAsync(
            string blobName,
            CancellationToken cancellationToken = default)
        {
            return GetBlobAsync(string.Empty, blobName, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<T> GetAsync<T>(
            string named,
            string blobName,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(blobName))
            {
                throw new ArgumentException(nameof(blobName));
            }

            string data;

            using (var stream = await GetAsync(named, blobName, cancellationToken))
            {
                if (stream == null)
                {
                    return default!;
                }

                stream.Seek(0, SeekOrigin.Begin);
                using (var reader = new StreamReader(stream))
                {
                    data = await reader.ReadToEndAsync();
                }
            }

            if (string.IsNullOrWhiteSpace(data))
            {
                return default!;
            }

            if (typeof(T).IsSimpleType())
            {
                // Assumption: Item was stored 'raw' and not serialized as Json.
                //             No need to do anything special, just use the current data.
                return (T)ConvertFromText(data, typeof(T));
            }

            // Assumption: Item was probably serialized (because it was not a simple type), so we now deserialize it.
            var item = JsonConvert.DeserializeObject<T>(data);
            return item!;
        }

        /// <inheritdoc />
        public Task<T> GetAsync<T>(
            string blobName,
            CancellationToken cancellationToken = default)
        {
            return GetAsync<T>(string.Empty, blobName, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<string> AddAsync(
            string named,
            byte[] content,
            string? blobId = default,
            string? contentType = default,
            CancellationToken cancellationToken = default)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            using var stream = new MemoryStream(content);

            // the stream upload always returns the blob name.
            var added = await AddAsync(named, stream, blobId, contentType, cancellationToken);
            return added!;
        }

        // <inheritdoc />
        public Task<string> AddAsync(
            byte[] content,
            string? blobId = default,
            string? contentType = default,
            CancellationToken cancellationToken = default)
        {
            return AddAsync(string.Empty, content, blobId, contentType, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<string?> AddAsync(
            string named,
            Stream content,
            string? blobId = default,
            string? contentType = default,
            CancellationToken cancellationToken = default)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            if (string.IsNullOrWhiteSpace(blobId))
            {
                blobId = Guid.NewGuid().ToString();
            }

            var container = await GetNamedContainer(named, cancellationToken).Value;

            var blob = container.GetBlobClient(blobId);

            var uploadOptions = new BlobUploadOptions();
            if (!string.IsNullOrWhiteSpace(contentType))
            {
                uploadOptions.HttpHeaders = new BlobHttpHeaders { ContentType = contentType };
            }

            await blob.UploadAsync(content, uploadOptions, cancellationToken);

            return blobId;
        }

        /// <inheritdoc />
        public Task<string?> AddAsync(
            Stream content,
            string? blobId = default,
            string? contentType = default,
            CancellationToken cancellationToken = default)
        {
            return AddAsync(string.Empty, content, blobId, contentType, cancellationToken);
        }

        /// <inheritdoc />
        public Task<string> AddAsync(
            string named,
            object item,
            string blobId,
            Encoding encoding,
            CancellationToken cancellationToken = default)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            string data;
            string contentType;

            if (item.GetType().IsSimpleType())
            {
                // No need to convert this item to json.
                data = ConvertToText(item);
                contentType = "text/plain";
            }
            else
            {
                data = JsonConvert.SerializeObject(item);
                contentType = "application/json";
            }

            var bytes = encoding.GetBytes(data);

            return AddAsync(named, bytes, blobId, contentType, cancellationToken);
        }

        /// <inheritdoc />
        public Task<string> AddAsync(
            object item,
            string blobId,
            Encoding encoding,
            CancellationToken cancellationToken = default)
        {
            return AddAsync(string.Empty, item, blobId, encoding, cancellationToken);
        }

        /// <inheritdoc />
        public Task<string> AddAsync(
            string named,
            object item,
            string? blobId = null,
            CancellationToken cancellationToken = default)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            return AddAsync(named, item, blobId ?? Guid.NewGuid().ToString(), Encoding.UTF8, cancellationToken);
        }

        /// <inheritdoc />
        public Task<string> AddAsync(
            object item,
            string? blobId = null,
            CancellationToken cancellationToken = default)
        {
            return AddAsync(string.Empty, item, blobId, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<string?> AddAsync(
            string named,
            Uri sourceUri,
            string? blobId = default,
            string? contentType = default,
            CancellationToken cancellationToken = default)
        {
            if (sourceUri == null)
            {
                throw new ArgumentNullException(nameof(sourceUri));
            }

            if (string.IsNullOrWhiteSpace(blobId))
            {
                blobId = Guid.NewGuid()
                             .ToString();
            }

            var container = await GetNamedContainer(named, cancellationToken).Value;

            var blob = container.GetBlobClient(blobId);

            var operation = await blob.StartCopyFromUriAsync(sourceUri, (BlobCopyFromUriOptions?)null, cancellationToken);

            // wait until the server side copy completes.
            await operation.WaitForCompletionAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(contentType))
            {
                await blob.SetHttpHeadersAsync(new BlobHttpHeaders { ContentType = contentType }, cancellationToken: cancellationToken);
            }

            return blobId;
        }

        /// <inheritdoc />
        public Task<string?> AddAsync(
            Uri sourceUri,
            string? blobId = default,
            string? contentType = default,
            CancellationToken cancellationToken = default)
        {
            return AddAsync(string.Empty, sourceUri, blobId, contentType, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<IList<string>> AddBatchAsync<T>(
            string named,
            IEnumerable<T> items,
            Encoding encoding,
            int batchSize = 25,
            CancellationToken cancellationToken = default)
        {
            if (batchSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(batchSize));
            }

            var itemCount = items.Count();
            var finalBatchSize = itemCount > batchSize ? batchSize : itemCount;

            var blobIds = new List<string>();

            foreach (var batch in items.Batch<T>(finalBatchSize))
            {
                var tasks = batch.Select(item =>
                {
                    if (item != null)
                    {
                        return AddAsync(named, item, Guid.NewGuid().ToString(), encoding, cancellationToken);
                    }
                    else
                    {
                        return Task.FromResult(string.Empty);
                    }
                });

                // executing batch
                var results = await Task.WhenAll(tasks);

                blobIds.AddRange(results);
            }

            return blobIds;
        }

        /// <inheritdoc />
        public Task<IList<string>> AddBatchAsync<T>(
            IEnumerable<T> items,
            Encoding encoding,
            int batchSize = 25,
            CancellationToken cancellationToken = default)
        {
            return AddBatchAsync<T>(string.Empty, items, encoding, batchSize, cancellationToken);
        }

        /// <inheritdoc />
        public Task<IList<string>> AddBatchAsync<T>(
            string named,
            IEnumerable<T> items,
            int batchSize = 25,
            CancellationToken cancellationToken = default)
        {
            return AddBatchAsync(named, items, Encoding.UTF8, batchSize, cancellationToken);
        }

        /// <inheritdoc />
        public Task<IList<string>> AddBatchAsync<T>(
            IEnumerable<T> items,
            int batchSize = 25,
            CancellationToken cancellationToken = default)
        {
            return AddBatchAsync<T>(string.Empty, items, batchSize, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<bool> DeleteAsync(
            string named,
            string blobName,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(blobName))
            {
                throw new ArgumentException(nameof(blobName));
            }

            var container = await GetNamedContainer(named, cancellationToken).Value;

            var blob = container.GetBlobClient(blobName);

            var response = await blob.DeleteIfExistsAsync(cancellationToken: cancellationToken);

            return response.Value;
        }

        /// <inheritdoc />
        public Task<bool> DeleteAsync(
            string blobName,
            CancellationToken cancellationToken = default)
        {
            return DeleteAsync(string.Empty, blobName, cancellationToken);
        }

        /// <inheritdoc />
        public async Task SaveAsync(
            byte[] data,
            string pathLocation,
            string fileName,
            FileMode mode = FileMode.Create,
            CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(pathLocation))
            {
                Directory.CreateDirectory(pathLocation);
            }

            var fileLocation = Path.Combine(pathLocation, fileName);

            using var fs = new FileStream(fileLocation, mode, FileAccess.ReadWrite, FileShare.ReadWrite);
            await fs.WriteAsync(data, 0, data.Length, cancellationToken);
        }

        /// <inheritdoc />
        public Lazy<Task<BlobContainerClient>> GetNamedContainer(string named, CancellationToken cancellationToken = default)
        {
            if (_namedContainers.TryGetValue(named, out var container))
            {
                return container;
            }

            var options = _storageBlobOptionsMonitor.Get(named);

            var storageOptions = _storageAccountOptionsFactory.Create(options.AccountName);

            var containerName = string.IsNullOrEmpty(options.ContainerName) ? storageOptions.SasContainerName : options.ContainerName;
            if (string.IsNullOrWhiteSpace(containerName))
            {
                throw new ArgumentNullException($"Please make sure that {nameof(options.ContainerName)} is registered");
            }

            var createdContainer = new Lazy<Task<BlobContainerClient>>(() => CreateBlobContainerClient(options, containerName!, storageOptions, cancellationToken));

            _namedContainers.AddOrUpdate(named, createdContainer, (_, __) => createdContainer);

            return createdContainer;
        }

        private static object ConvertFromText(string data, Type type)
        {
            var underlying = Nullable.GetUnderlyingType(type) ?? type;

            if (underlying.IsEnum)
            {
                // Accepts the name as well as the legacy Json form (a number, optionally quoted).
                var value = data.Trim();
                if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                {
                    value = value.Substring(1, value.Length - 2);
                }

                return Enum.Parse(underlying, value, ignoreCase: true);
            }

            if (underlying == typeof(Guid))
            {
                return Guid.Parse(data);
            }

            if (underlying == typeof(TimeSpan))
            {
                return TimeSpan.Parse(data, CultureInfo.CurrentCulture);
            }

            if (underlying == typeof(DateTimeOffset))
            {
                return DateTimeOffset.Parse(data, CultureInfo.CurrentCulture, DateTimeStyles.None);
            }

            return Convert.ChangeType(data, underlying);
        }

        private static string ConvertToText(object item)
        {
            // "O" keeps sub-second precision; every other simple type keeps its current-culture text.
            if (item is DateTimeOffset dateTimeOffset)
            {
                return dateTimeOffset.ToString("O", CultureInfo.InvariantCulture);
            }

            return item.ToString() ?? string.Empty;
        }

        private async Task<BlobContainerClient> CreateBlobContainerClient(
            StorageBlobOptions options,
            string containerName,
            StorageAccountOptions storageAccountOptions,
            CancellationToken cancellationToken = default)
        {
            if (storageAccountOptions.Account == null)
            {
                throw new NullReferenceException($"{nameof(storageAccountOptions.Account)} wasn't created");
            }

            var sw = ValueStopwatch.StartNew();

            var account = await storageAccountOptions.Account.Value;

            var container = account.GetBlobContainerClient(containerName);

            var created = await container.CreateIfNotExistsAsync(options.PublicAccessType, cancellationToken: cancellationToken);
            if (created != null && created.GetRawResponse().Status == 201)
            {
                _logger.LogInformation("[Azure Blob] No Azure Blob [{blobName}] found - so one was auto created.", containerName);
            }
            else
            {
                _logger.LogInformation("[Azure Blob] Using existing Azure Blob:[{blobName}].", containerName);
            }

            _logger.LogInformation("[Azure Blob][{methodName}] Elapsed: {elapsed}sec", nameof(CreateBlobContainerClient), sw.GetElapsedTime().TotalSeconds);

            return container;
        }
    }
}
