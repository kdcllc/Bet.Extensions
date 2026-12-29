using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;

using Microsoft.Azure.Cosmos.Table;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class StorageTableTests
    {
        private readonly Mock<CloudTable> _table = StorageTestHelpers.Table();
        private readonly StorageTable<StorageTableOptions> _sut;

        public StorageTableTests()
        {
            _sut = Create(new StorageTableOptions { TableName = "t" }, new StorageAccountOptions());
            StorageTestHelpers.Inject<Task<CloudTable>>(_sut, "_namedTables", string.Empty, Task.FromResult(_table.Object));
        }

        [Fact]
        public void Constructor_Rejects_Null_Dependencies()
        {
            var tables = StorageTestHelpers.Monitor(new StorageTableOptions()).Object;
            var accounts = StorageTestHelpers.Monitor(new StorageAccountOptions()).Object;
            var logger = NullLogger<StorageTable<StorageTableOptions>>.Instance;

            Assert.Throws<ArgumentNullException>(() => new StorageTable<StorageTableOptions>(null!, accounts, logger));
            Assert.Throws<ArgumentNullException>(() => new StorageTable<StorageTableOptions>(tables, null!, logger));
            Assert.Throws<ArgumentNullException>(() => new StorageTable<StorageTableOptions>(tables, accounts, null!));
        }

        [Fact]
        public async Task GetNamedTable_Without_ConnectionString_Throws_NullReference()
        {
            var sut = Create(new StorageTableOptions { TableName = "t" }, new StorageAccountOptions { ConnectionString = string.Empty });

            var ex = await Assert.ThrowsAsync<NullReferenceException>(() => sut.GetNamedTable("x"));

            Assert.Contains("Connection String", ex.Message);
        }

        [Fact]
        public async Task GetNamedTable_Returns_Cached_Table_For_Same_Name()
        {
            Assert.Same(_table.Object, await _sut.GetNamedTable(string.Empty));
            Assert.Same(_table.Object, await _sut.GetNamedTable(string.Empty));
        }

        [Fact]
        public async Task InsertAsync_Returns_Inserted_Entity()
        {
            var entity = new TestEntity { PartitionKey = "p", RowKey = "r" };
            SetupExecute(entity);

            Assert.Same(entity, await _sut.InsertAsync(string.Empty, entity));
            Assert.Same(entity, await _sut.InsertOrReplaceAsync(string.Empty, entity));
            Assert.Same(entity, await _sut.InsertOrUpdateAsync(string.Empty, entity));
            _table.Verify(t => t.ExecuteAsync(It.IsAny<TableOperation>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
        }

        [Fact]
        public async Task GetAsync_Returns_Entity_And_Validates_Keys()
        {
            var entity = new TestEntity { PartitionKey = "p", RowKey = "r" };
            SetupExecute(entity);

            Assert.Same(entity, await _sut.GetAsync<TestEntity>(string.Empty, "p", "r"));
            await Assert.ThrowsAsync<ArgumentException>(() => _sut.GetAsync<TestEntity>(string.Empty, " ", "r"));
        }

        [Fact]
        public async Task ExistsAsync_Returns_False_When_Entity_Missing()
        {
            SetupExecute(null);

            Assert.False(await _sut.ExistsAsync(string.Empty, "p", "r"));
            Assert.False(await _sut.ExistsAsync(string.Empty, new TestEntity { PartitionKey = "p", RowKey = "r" }));
        }

        [Fact(Skip = "BUG: ExistsAsync casts the retrieved entity (TableResult.Result) to TableResult, so an existing entity throws InvalidCastException instead of returning true — src/Bet.Extensions.AzureStorage/StorageTable.cs:154")]
        public async Task ExistsAsync_Returns_True_When_Entity_Present()
        {
            SetupExecute(new DynamicTableEntity("p", "r"));

            Assert.True(await _sut.ExistsAsync(string.Empty, "p", "r"));
        }

        [Fact]
        public async Task DeleteAsync_Executes_Delete()
        {
            var entity = new TableEntity("p", "r") { ETag = "*" };
            TableOperation? captured = null;
            var expected = new TableResult();
            _table.Setup(t => t.ExecuteAsync(It.IsAny<TableOperation>(), It.IsAny<CancellationToken>()))
                .Callback<TableOperation, CancellationToken>((o, _) => captured = o)
                .ReturnsAsync(expected);

            var result = await _sut.DeleteAsync(string.Empty, entity);

            Assert.Same(expected, result);
            Assert.Equal(TableOperationType.Delete, captured!.OperationType);
        }

        [Fact]
        public async Task QueryAsync_Returns_All_Query_Results()
        {
            var query = new TableQuery<TestEntity>();
            var entity = new TestEntity { Value = "a" };
            _table.Setup(t => t.ExecuteQuerySegmentedAsync(query, It.IsAny<TableContinuationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { entity }, null));

            var result = await _sut.QueryAsync(string.Empty, query);

            Assert.Same(entity, Assert.Single(result));
        }

        [Fact]
        public async Task QueryAsync_With_Processor_Applies_It()
        {
            var query = new TableQuery<TestEntity>();
            _table.Setup(t => t.ExecuteQuerySegmentedAsync(query, It.IsAny<TableContinuationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { new TestEntity { Value = "a" } }, null));

            var result = await _sut.QueryAsync(string.Empty, query, e =>
            {
                e.Value += "!";
                return e;
            });

            Assert.Equal("a!", Assert.Single(result).Value);
        }

        [Fact]
        public async Task BatchInsertOrUpdateAsync_Splits_Entities_By_BatchSize()
        {
            var batches = new List<int>();
            _table.Setup(t => t.ExecuteBatchAsync(It.IsAny<TableBatchOperation>(), It.IsAny<CancellationToken>()))
                .Callback<TableBatchOperation, CancellationToken>((b, _) => batches.Add(b.Count))
                .ReturnsAsync(new TableBatchResult());
            var entities = Enumerable.Range(1, 5).Select(i => new TestEntity { PartitionKey = "p", RowKey = i.ToString() }).ToList();

            var results = await _sut.BatchInsertOrUpdateAsync(string.Empty, entities, 2);

            Assert.Equal(3, results.Count());
            Assert.Equal(new[] { 2, 2, 1 }, batches);
        }

        [Fact]
        public async Task BatchInsertOrUpdateAsync_Validates_Arguments()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.BatchInsertOrUpdateAsync<TestEntity>(string.Empty, null!));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _sut.BatchInsertOrUpdateAsync(string.Empty, new[] { new TestEntity() }, 0));
        }

        [Fact]
        public async Task DeleteBatchAsync_Deletes_Queried_Entities_In_Batches()
        {
            var query = new TableQuery<TestEntity>();
            var rows = Enumerable.Range(1, 3).Select(i => new TestEntity { PartitionKey = "p", RowKey = i.ToString(), ETag = "*" }).ToList();
            _table.Setup(t => t.ExecuteQuerySegmentedAsync(query, It.IsAny<TableContinuationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(rows, null));
            var batches = new List<TableBatchOperation>();
            _table.Setup(t => t.ExecuteBatchAsync(It.IsAny<TableBatchOperation>(), It.IsAny<CancellationToken>()))
                .Callback<TableBatchOperation, CancellationToken>((b, _) => batches.Add(b))
                .ReturnsAsync(new TableBatchResult());

            var results = await _sut.DeleteBatchAsync(query, 2);

            Assert.Equal(2, results.Count());
            Assert.Equal(new[] { 2, 1 }, batches.Select(b => b.Count));
            Assert.All(batches.SelectMany(b => b), o => Assert.Equal(TableOperationType.Delete, o.OperationType));
        }

        private static StorageTable<StorageTableOptions> Create(StorageTableOptions options, StorageAccountOptions account)
        {
            return new StorageTable<StorageTableOptions>(
                StorageTestHelpers.Monitor(options).Object,
                StorageTestHelpers.Monitor(account).Object,
                NullLogger<StorageTable<StorageTableOptions>>.Instance);
        }

        private void SetupExecute(object? result)
        {
            _table.Setup(t => t.ExecuteAsync(It.IsAny<TableOperation>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TableResult { Result = result });
        }
    }
}
