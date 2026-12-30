using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.Data.Tables;

using Bet.Extensions.AzureStorage.Options;

namespace Bet.Extensions.AzureStorage
{
    public interface IStorageTable<TOptions> where TOptions : StorageTableOptions
    {
        /// <summary>
        /// Inserts or merges entities in batches (Azure Table transactions). Entities are grouped by
        /// partition key because a transaction can only target a single partition.
        /// </summary>
        /// <typeparam name="T">The entity type.</typeparam>
        /// <param name="named">The named options for the table.</param>
        /// <param name="entities">The entities.</param>
        /// <param name="batchSize">The maximum number of entities per transaction (max 100). The default is 100.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The transaction responses.</returns>
        Task<IEnumerable<Response<IReadOnlyList<Response>>>> BatchInsertOrUpdateAsync<T>(
            string named,
            IEnumerable<T> entities,
            int batchSize = 100,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Checks if entity exists by partition and row keys.
        /// </summary>
        Task<bool> ExistsAsync(
            string named,
            string partitionKey,
            string rowkey,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Checks if entity exists.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<bool> ExistsAsync<T>(
            string named,
            T entity,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Gets the entity or <c>null</c> if it doesn't exist.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<T?> GetAsync<T>(
            string named,
            string partitionKey,
            string rowKey,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Inserts the entity (fails if it already exists).
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<T> InsertAsync<T>(
            string named,
            T entity,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Inserts or merges the entity.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<T> InsertOrUpdateAsync<T>(
            string named,
            T entity,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Inserts or replaces the entity.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<T> InsertOrReplaceAsync<T>(
            string named,
            T entity,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Deletes the entity (unconditionally if the entity has no ETag).
        /// </summary>
        Task<Response> DeleteAsync(
            string named,
            ITableEntity entity,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Queries the table with a LINQ expression filter. Continuation is handled through <c>AsyncPageable</c>.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<IList<T>> QueryAsync<T>(
            string named,
            Expression<Func<T, bool>> filter,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Queries the table with an OData filter. Continuation is handled through <c>AsyncPageable</c>.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<IList<T>> QueryAsync<T>(
            string named,
            string? filter,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Queries the table with a LINQ expression filter and processes each result.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<IList<T>> QueryAsync<T>(
            string name,
            Expression<Func<T, bool>> filter,
            Func<T, T> processResult,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Queries the table with an OData filter and processes each result.
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<IList<T>> QueryAsync<T>(
            string name,
            string? filter,
            Func<T, T> processResult,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Gets named instance of the Azure Table (created if it doesn't exist).
        /// </summary>
        Task<TableClient> GetNamedTable(string namedTable, CancellationToken cancellationToken = default);

        /// <summary>
        /// Deletes entities matching the filter in batches (transactions per partition key).
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<IEnumerable<Response<IReadOnlyList<Response>>>> DeleteBatchAsync<T>(
            string named,
            Expression<Func<T, bool>> filter,
            int batchSize = 100,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();

        /// <summary>
        /// Deletes entities matching the filter in batches (transactions per partition key).
        /// </summary>
        /// <typeparam name="T">The table entity type.</typeparam>
        Task<IEnumerable<Response<IReadOnlyList<Response>>>> DeleteBatchAsync<T>(
            Expression<Func<T, bool>> filter,
            int batchSize = 100,
            CancellationToken cancellationToken = default) where T : class, ITableEntity, new();
    }
}
