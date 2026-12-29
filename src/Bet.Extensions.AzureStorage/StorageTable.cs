using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.Data.Tables;

using Bet.Extensions.AzureStorage.Options;
using Bet.Extensions.Logging;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bet.Extensions.AzureStorage
{
    /// <inheritdoc />
    public class StorageTable<TOptions> : IStorageTable<TOptions> where TOptions : StorageTableOptions
    {
        private readonly ILogger<StorageTable<TOptions>> _logger;
        private readonly ExecutionLogger _executionLogger;

        private readonly ConcurrentDictionary<string, Task<TableClient>> _namedTables = new ConcurrentDictionary<string, Task<TableClient>>();
        private readonly IOptionsMonitor<TOptions> _storageTableOptionsMonitor;
        private readonly IOptionsMonitor<StorageAccountOptions> _storageAccountOptionsMonitor;

        public StorageTable(
            IOptionsMonitor<TOptions> storageTableOptionsMonitor,
            IOptionsMonitor<StorageAccountOptions> storageAccountOptionsMonitor,
            ILogger<StorageTable<TOptions>> logger)
        {
            _storageTableOptionsMonitor = storageTableOptionsMonitor ?? throw new ArgumentNullException(nameof(storageTableOptionsMonitor));
            _storageAccountOptionsMonitor = storageAccountOptionsMonitor ?? throw new ArgumentNullException(nameof(storageAccountOptionsMonitor));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));

            _executionLogger = new ExecutionLogger(_logger);
        }

        /// <inheritdoc />
        public Task<IEnumerable<Response<IReadOnlyList<Response>>>> BatchInsertOrUpdateAsync<T>(
            string named,
            IEnumerable<T> entities,
            int batchSize = 100,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            if (entities == null)
            {
                throw new ArgumentNullException(nameof(entities));
            }

            if (batchSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(batchSize));
            }

            return _executionLogger.ExecuteAndLogAsync(
                async () =>
                {
                    var table = await GetNamedTable(named, cancellationToken);
                    return await table.SubmitBatchAsync(entities, TableTransactionActionType.UpsertMerge, batchSize, cancellationToken);
                },
                nameof(BatchInsertOrUpdateAsync));
        }

        public async Task<IEnumerable<Response<IReadOnlyList<Response>>>> DeleteBatchAsync<T>(
            string named,
            Expression<Func<T, bool>> filter,
            int batchSize = 100,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            var table = await GetNamedTable(named, cancellationToken);

            var entities = await table.ExecuteQueryAsync(filter, null, cancellationToken);

            return await table.SubmitBatchAsync(entities, TableTransactionActionType.Delete, batchSize, cancellationToken);
        }

        public Task<IEnumerable<Response<IReadOnlyList<Response>>>> DeleteBatchAsync<T>(
            Expression<Func<T, bool>> filter,
            int batchSize = 100,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            return DeleteBatchAsync<T>(string.Empty, filter, batchSize, cancellationToken);
        }

        public async Task<Response> DeleteAsync(
            string named,
            ITableEntity entity,
            CancellationToken cancellationToken = default)
        {
            var table = await GetNamedTable(named, cancellationToken);

            return await _executionLogger.ExecuteAndLogAsync(
                async () => await table.DeleteAsync(entity, cancellationToken),
                nameof(DeleteAsync));
        }

        public async Task<IList<T>> QueryAsync<T>(
            string named,
            Expression<Func<T, bool>> filter,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            var table = await GetNamedTable(named, cancellationToken);

            return await _executionLogger.ExecuteAndLogAsync(
                async () => await table.ExecuteQueryAsync(filter, null, cancellationToken),
                nameof(QueryAsync));
        }

        public async Task<IList<T>> QueryAsync<T>(
            string named,
            string? filter,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            var table = await GetNamedTable(named, cancellationToken);

            return await _executionLogger.ExecuteAndLogAsync(
                async () => await table.ExecuteQueryAsync<T>(filter, null, cancellationToken),
                nameof(QueryAsync));
        }

        public async Task<IList<T>> QueryAsync<T>(
            string name,
            Expression<Func<T, bool>> filter,
            Func<T, T> processResult,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            var table = await GetNamedTable(name, cancellationToken);

            return await _executionLogger.ExecuteAndLogAsync(
                async () => await table.ForEachQueryResultAsync(filter, processResult, null, cancellationToken),
                nameof(QueryAsync));
        }

        public async Task<IList<T>> QueryAsync<T>(
            string name,
            string? filter,
            Func<T, T> processResult,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            var table = await GetNamedTable(name, cancellationToken);

            return await _executionLogger.ExecuteAndLogAsync(
                async () => await table.ForEachQueryResultAsync(filter, processResult, null, cancellationToken),
                nameof(QueryAsync));
        }

        public async Task<bool> ExistsAsync(
            string named,
            string partitionKey,
            string rowkey,
            CancellationToken cancellationToken = default)
        {
            var table = await GetNamedTable(named, cancellationToken);

            return await _executionLogger.ExecuteAndLogAsync(
                async () => (await table.GetEntityIfExistsAsync<TableEntity>(partitionKey, rowkey, null, cancellationToken)).HasValue,
                nameof(ExistsAsync));
        }

        public async Task<bool> ExistsAsync<T>(
            string named,
            T entity,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            return await ExistsAsync(named, entity.PartitionKey, entity.RowKey, cancellationToken);
        }

        public async Task<T?> GetAsync<T>(
            string named,
            string partitionKey,
            string rowKey,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            var table = await GetNamedTable(named, cancellationToken);

            return await _executionLogger.ExecuteAndLogAsync(
                async () => await table.GetEntityAsync<T>(partitionKey, rowKey, cancellationToken),
                nameof(GetAsync));
        }

        public async Task<T> InsertAsync<T>(
            string named,
            T entity,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            var table = await GetNamedTable(named, cancellationToken);

            return await _executionLogger.ExecuteAndLogAsync(
                async () => await table.InsertAsync(entity, cancellationToken),
                nameof(InsertAsync));
        }

        public async Task<T> InsertOrReplaceAsync<T>(
            string named,
            T entity,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            var table = await GetNamedTable(named, cancellationToken);

            return await _executionLogger.ExecuteAndLogAsync(
               async () => await table.InsertOrReplaceAsync(entity, cancellationToken),
               nameof(InsertOrReplaceAsync));
        }

        public async Task<T> InsertOrUpdateAsync<T>(
            string named,
            T entity,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            var table = await GetNamedTable(named, cancellationToken);

            return await _executionLogger.ExecuteAndLogAsync(
               async () => await table.InsertOrMergeAsync(entity, cancellationToken),
               nameof(InsertOrUpdateAsync));
        }

        public Task<TableClient> GetNamedTable(string namedTable, CancellationToken cancellationToken = default)
        {
            if (_namedTables.TryGetValue(namedTable, out var container))
            {
                return container;
            }

            var options = _storageTableOptionsMonitor.Get(namedTable);
            var storageOptions = _storageAccountOptionsMonitor.Get(options.AccountName);

            var createdContainer = Task.Run(() => CreateOrGetTable(options, storageOptions, cancellationToken));

            _namedTables.AddOrUpdate(namedTable, createdContainer, (_, __) => createdContainer);

            return createdContainer;
        }

        private async Task<TableClient> CreateOrGetTable(
            StorageTableOptions options,
            StorageAccountOptions storageOptions,
            CancellationToken cancellationToken = default)
        {
            if (storageOptions.Account == null)
            {
                throw new NullReferenceException($"{nameof(storageOptions.Account)} wasn't created please make sure the storage account is configured.");
            }

            var sw = ValueStopwatch.StartNew();

            var account = await storageOptions.Account.Value;

            var table = account.GetTableClient(options.TableName);

            var response = await table.CreateIfNotExistsAsync(cancellationToken);
            if (response?.Value != null)
            {
                _logger.LogInformation("[Azure Table] No Azure Table [{tableName}] found - so one was auto created.", options.TableName);
            }
            else
            {
                _logger.LogInformation("[Azure Table] Using existing Azure Table:[{tableName}].", options.TableName);
            }

            _logger.LogInformation("[Azure Table][{methodName}] Elapsed: {seconds}sec", nameof(CreateOrGetTable), sw.GetElapsedTime().TotalSeconds);

            return table;
        }
    }
}
