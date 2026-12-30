using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.Data.Tables;

namespace Bet.Extensions.AzureStorage
{
    public static class StorageTableExtensions
    {
        /// <summary>
        /// Gets the entity or <c>null</c> when it doesn't exist.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        public static async Task<T?> GetEntityAsync<T>(
            this TableClient table,
            string partitionKey,
            string rowKey,
            CancellationToken cancellationToken) where T : class, ITableEntity, new()
        {
            if (table == null)
            {
                throw new ArgumentNullException(nameof(table));
            }

            if (string.IsNullOrWhiteSpace(partitionKey))
            {
                throw new ArgumentException("IsNullOrWhiteSpace", nameof(partitionKey));
            }

            if (string.IsNullOrWhiteSpace(rowKey))
            {
                throw new ArgumentException("IsNullOrWhiteSpace", nameof(rowKey));
            }

            var response = await table.GetEntityIfExistsAsync<T>(partitionKey, rowKey, null, cancellationToken);

            return response.HasValue ? response.Value : null;
        }

        /// <summary>
        /// Executes the query (OData filter) and reads all pages of the <see cref="AsyncPageable{T}"/>.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        /// <param name="table">The table.</param>
        /// <param name="filter">The OData filter.</param>
        /// <param name="maxResults">The optional max number of results to return.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public static Task<IList<T>> ExecuteQueryAsync<T>(
            this TableClient table,
            string? filter,
            int? maxResults = null,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            return ForEachQueryResultAsync<T>(table, filter, item => item, maxResults, cancellationToken);
        }

        /// <summary>
        /// Executes the query (LINQ expression) and reads all pages of the <see cref="AsyncPageable{T}"/>.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        public static Task<IList<T>> ExecuteQueryAsync<T>(
            this TableClient table,
            Expression<Func<T, bool>> filter,
            int? maxResults = null,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            return ForEachQueryResultAsync(table, filter, item => item, maxResults, cancellationToken);
        }

        public static async Task<IList<T>> ForEachQueryResultAsync<T>(
            this TableClient table,
            string? filter,
            Func<T, T> processResult,
            int? maxResults = null,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            if (table == null)
            {
                throw new ArgumentNullException(nameof(table));
            }

            return await CollectAsync(
                table.QueryAsync<T>(filter, null, null, cancellationToken),
                processResult,
                maxResults,
                cancellationToken);
        }

        public static async Task<IList<T>> ForEachQueryResultAsync<T>(
            this TableClient table,
            Expression<Func<T, bool>> filter,
            Func<T, T> processResult,
            int? maxResults = null,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            if (table == null)
            {
                throw new ArgumentNullException(nameof(table));
            }

            return await CollectAsync(
                table.QueryAsync<T>(filter, null, null, cancellationToken),
                processResult,
                maxResults,
                cancellationToken);
        }

        /// <summary>
        /// Processes every query result with an async callback; the callback returns <c>false</c> to stop.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        public static async Task ForEachQueryResultAsync<T>(
            this TableClient table,
            string? filter,
            Func<T, Task<bool>> processResultAsync,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new()
        {
            if (table == null)
            {
                throw new ArgumentNullException(nameof(table));
            }

            await foreach (var item in table.QueryAsync<T>(filter, null, null, cancellationToken))
            {
                if (!await processResultAsync(item))
                {
                    break;
                }
            }
        }

        public static async Task<T> InsertAsync<T>(
            this TableClient table,
            T entity,
            CancellationToken cancellationToken) where T : class, ITableEntity, new()
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            await table.AddEntityAsync(entity, cancellationToken).ConfigureAwait(false);

            return entity;
        }

        public static async Task<T> InsertOrMergeAsync<T>(
            this TableClient table,
            T entity,
            CancellationToken cancellationToken) where T : class, ITableEntity, new()
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            await table.UpsertEntityAsync(entity, TableUpdateMode.Merge, cancellationToken).ConfigureAwait(false);

            return entity;
        }

        public static async Task<T> InsertOrReplaceAsync<T>(
            this TableClient table,
            T entity,
            CancellationToken cancellationToken) where T : class, ITableEntity, new()
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            await table.UpsertEntityAsync(entity, TableUpdateMode.Replace, cancellationToken).ConfigureAwait(false);

            return entity;
        }

        /// <summary>
        /// Submits the entities as transactions. Entities are grouped by partition key and chunked by <paramref name="batchSize"/> (max 100).
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        public static async Task<IEnumerable<Response<IReadOnlyList<Response>>>> SubmitBatchAsync<T>(
            this TableClient table,
            IEnumerable<T> entities,
            TableTransactionActionType actionType,
            int batchSize,
            CancellationToken cancellationToken) where T : class, ITableEntity
        {
            if (table == null)
            {
                throw new ArgumentNullException(nameof(table));
            }

            if (entities == null)
            {
                throw new ArgumentNullException(nameof(entities));
            }

            if (batchSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(batchSize));
            }

            batchSize = Math.Min(batchSize, 100);

            var results = new List<Response<IReadOnlyList<Response>>>();

            foreach (var partition in entities.GroupBy(e => e.PartitionKey))
            {
                var rows = partition.ToList();
                for (var offset = 0; offset < rows.Count; offset += batchSize)
                {
                    var actions = rows
                        .Skip(offset)
                        .Take(batchSize)
                        .Select(e => new TableTransactionAction(actionType, e))
                        .ToList();

                    results.Add(await table.SubmitTransactionAsync(actions, cancellationToken));
                }
            }

            return results;
        }

        public static async Task<Response> DeleteAsync(
            this TableClient table,
            ITableEntity entity,
            CancellationToken cancellationToken)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            var etag = entity.ETag == default ? ETag.All : entity.ETag;

            return await table.DeleteEntityAsync(entity.PartitionKey, entity.RowKey, etag, cancellationToken);
        }

        private static async Task<IList<T>> CollectAsync<T>(
            AsyncPageable<T> pageable,
            Func<T, T> processResult,
            int? maxResults,
            CancellationToken cancellationToken)
            where T : class
        {
            var items = new List<T>();

            await foreach (var item in pageable.WithCancellation(cancellationToken))
            {
                items.Add(processResult(item));

                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                if (maxResults != null && items.Count >= maxResults.Value)
                {
                    break;
                }
            }

            return items;
        }
    }
}
