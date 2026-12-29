using System;

using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;

namespace Bet.Extensions.AzureStorage.Options
{
    /// <summary>
    /// The set of Azure Storage service clients (Blob, Queue, Table) for a single storage account.
    /// All members are virtual so that tests can replace the Azure clients with mocks.
    /// </summary>
    public class StorageAccountClients
    {
        private readonly BlobServiceClient? _blobService;
        private readonly QueueServiceClient? _queueService;
        private readonly TableServiceClient? _tableService;

        public StorageAccountClients(
            BlobServiceClient blobService,
            QueueServiceClient queueService,
            TableServiceClient tableService)
        {
            _blobService = blobService ?? throw new ArgumentNullException(nameof(blobService));
            _queueService = queueService ?? throw new ArgumentNullException(nameof(queueService));
            _tableService = tableService ?? throw new ArgumentNullException(nameof(tableService));
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="StorageAccountClients"/> class.
        /// Intended for mocking.
        /// </summary>
        protected StorageAccountClients()
        {
        }

        public virtual BlobServiceClient BlobService => _blobService ?? throw new InvalidOperationException("Blob service client is not available.");

        public virtual QueueServiceClient QueueService => _queueService ?? throw new InvalidOperationException("Queue service client is not available.");

        public virtual TableServiceClient TableService => _tableService ?? throw new InvalidOperationException("Table service client is not available.");

        public virtual BlobContainerClient GetBlobContainerClient(string containerName) => BlobService.GetBlobContainerClient(containerName);

        public virtual QueueClient GetQueueClient(string queueName) => QueueService.GetQueueClient(queueName);

        public virtual TableClient GetTableClient(string tableName) => TableService.GetTableClient(tableName);
    }
}
