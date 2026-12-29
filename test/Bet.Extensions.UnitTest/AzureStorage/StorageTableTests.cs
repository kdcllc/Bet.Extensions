using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.Data.Tables;
using Azure.Data.Tables.Models;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class StorageTableTests
    {
        private readonly Mock<TableClient> _table = StorageTestHelpers.Table();
        private readonly StorageTable<StorageTableOptions> _sut;

        public StorageTableTests()
        {
            _sut = Create(new StorageTableOptions { TableName = "t" }, new StorageAccountOptions());
            StorageTestHelpers.Inject<Task<TableClient>>(_sut, "_namedTables", string.Empty, Task.FromResult(_table.Object));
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
        public async Task GetNamedTable_Without_Account_Throws_NullReference()
        {
            var sut = Create(new StorageTableOptions { TableName = "t" }, new StorageAccountOptions());

            var ex = await Assert.ThrowsAsync<NullReferenceException>(() => sut.GetNamedTable("x"));

            Assert.Contains("Account", ex.Message);
        }

        [Fact]
        public async Task GetNamedTable_Creates_Table_From_Account_Clients()
        {
            var clients = new Mock<StorageAccountClients>();
            clients.Setup(c => c.GetTableClient("mytable")).Returns(_table.Object);
            _table.Setup(t => t.CreateIfNotExistsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(TableModelFactory.TableItem("mytable")));
            var sut = Create(new StorageTableOptions { TableName = "mytable" }, StorageTestHelpers.AccountOptions(clients));

            var table = await sut.GetNamedTable("n");

            Assert.Same(_table.Object, table);
            _table.Verify(t => t.CreateIfNotExistsAsync(It.IsAny<CancellationToken>()), Times.Once);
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

            var result = await _sut.InsertAsync(string.Empty, entity);

            Assert.Same(entity, result);
            _table.Verify(t => t.AddEntityAsync(entity, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task InsertOrUpdateAsync_Upserts_With_Merge_Mode()
        {
            var entity = new TestEntity { PartitionKey = "p", RowKey = "r" };

            var result = await _sut.InsertOrUpdateAsync(string.Empty, entity);

            Assert.Same(entity, result);
            _table.Verify(t => t.UpsertEntityAsync(entity, TableUpdateMode.Merge, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task InsertOrReplaceAsync_Upserts_With_Replace_Mode()
        {
            var entity = new TestEntity { PartitionKey = "p", RowKey = "r" };

            await _sut.InsertOrReplaceAsync(string.Empty, entity);

            _table.Verify(t => t.UpsertEntityAsync(entity, TableUpdateMode.Replace, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetAsync_Returns_Entity_And_Validates_Keys()
        {
            var entity = new TestEntity { PartitionKey = "p", RowKey = "r" };
            _table.Setup(t => t.GetEntityIfExistsAsync<TestEntity>("p", "r", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Nullable(entity));

            Assert.Same(entity, await _sut.GetAsync<TestEntity>(string.Empty, "p", "r"));
            await Assert.ThrowsAsync<ArgumentException>(() => _sut.GetAsync<TestEntity>(string.Empty, " ", "r"));
        }

        [Fact]
        public async Task GetAsync_Returns_Null_When_Entity_Missing()
        {
            _table.Setup(t => t.GetEntityIfExistsAsync<TestEntity>("p", "missing", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Nullable<TestEntity>(null));

            Assert.Null(await _sut.GetAsync<TestEntity>(string.Empty, "p", "missing"));
        }

        [Fact]
        public async Task ExistsAsync_Returns_False_When_Entity_Missing()
        {
            _table.Setup(t => t.GetEntityIfExistsAsync<TableEntity>("p", "r", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Nullable<TableEntity>(null));

            Assert.False(await _sut.ExistsAsync(string.Empty, "p", "r"));
        }

        [Fact]
        public async Task ExistsAsync_Returns_True_When_Entity_Present()
        {
            _table.Setup(t => t.GetEntityIfExistsAsync<TableEntity>("p", "r", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Nullable(new TableEntity("p", "r")));

            Assert.True(await _sut.ExistsAsync(string.Empty, "p", "r"));
            Assert.True(await _sut.ExistsAsync(string.Empty, new TestEntity { PartitionKey = "p", RowKey = "r" }));
        }

        [Fact]
        public async Task DeleteAsync_Deletes_By_Keys_With_Wildcard_ETag_When_None()
        {
            await _sut.DeleteAsync(string.Empty, new TestEntity { PartitionKey = "p", RowKey = "r" });

            _table.Verify(t => t.DeleteEntityAsync("p", "r", ETag.All, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_Uses_Entity_ETag_When_Present()
        {
            var etag = new ETag("\"abc\"");

            await _sut.DeleteAsync(string.Empty, new TestEntity { PartitionKey = "p", RowKey = "r", ETag = etag });

            _table.Verify(t => t.DeleteEntityAsync("p", "r", etag, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task QueryAsync_Expression_Reads_All_Pages()
        {
            _table.Setup(t => t.QueryAsync<TestEntity>(It.IsAny<Expression<Func<TestEntity, bool>>>(), null, null, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<TestEntity>(
                    new[] { new TestEntity { RowKey = "1" } },
                    new[] { new TestEntity { RowKey = "2" }, new TestEntity { RowKey = "3" } }));

            var result = await _sut.QueryAsync<TestEntity>(string.Empty, e => e.PartitionKey == "p");

            Assert.Equal(new[] { "1", "2", "3" }, result.Select(r => r.RowKey));
        }

        [Fact]
        public async Task QueryAsync_OData_Filter_Is_Passed_To_Table()
        {
            _table.Setup(t => t.QueryAsync<TestEntity>("PartitionKey eq 'p'", null, null, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<TestEntity>(new[] { new TestEntity { RowKey = "1" } }));

            var result = await _sut.QueryAsync<TestEntity>(string.Empty, "PartitionKey eq 'p'");

            Assert.Single(result);
        }

        [Fact]
        public async Task QueryAsync_With_Processor_Applies_It()
        {
            _table.Setup(t => t.QueryAsync<TestEntity>(It.IsAny<Expression<Func<TestEntity, bool>>>(), null, null, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<TestEntity>(new[] { new TestEntity { RowKey = "1", Value = "a" } }));

            var result = await _sut.QueryAsync<TestEntity>(
                string.Empty,
                e => e.PartitionKey == "p",
                e =>
                {
                    e.Value = "processed";
                    return e;
                });

            Assert.Equal("processed", Assert.Single(result).Value);
        }

        [Fact]
        public async Task BatchInsertOrUpdateAsync_Groups_By_Partition_And_Splits_By_BatchSize()
        {
            var submitted = new List<List<TableTransactionAction>>();
            _table.Setup(t => t.SubmitTransactionAsync(It.IsAny<IEnumerable<TableTransactionAction>>(), It.IsAny<CancellationToken>()))
                .Callback<IEnumerable<TableTransactionAction>, CancellationToken>((a, _) => submitted.Add(a.ToList()))
                .ReturnsAsync(StorageTestHelpers.Resp<IReadOnlyList<Response>>(new List<Response>()));

            var entities = new[]
            {
                new TestEntity { PartitionKey = "a", RowKey = "1" },
                new TestEntity { PartitionKey = "a", RowKey = "2" },
                new TestEntity { PartitionKey = "a", RowKey = "3" },
                new TestEntity { PartitionKey = "b", RowKey = "1" },
            };

            var results = (await _sut.BatchInsertOrUpdateAsync(string.Empty, entities, 2)).ToList();

            Assert.Equal(3, results.Count);
            Assert.Equal(new[] { 2, 1, 1 }, submitted.Select(s => s.Count));
            Assert.All(submitted.SelectMany(s => s), a => Assert.Equal(TableTransactionActionType.UpsertMerge, a.ActionType));
            Assert.All(submitted, s => Assert.Single(s.Select(a => a.Entity.PartitionKey).Distinct()));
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
            var submitted = new List<List<TableTransactionAction>>();
            _table.Setup(t => t.QueryAsync<TestEntity>(It.IsAny<Expression<Func<TestEntity, bool>>>(), null, null, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<TestEntity>(
                    Enumerable.Range(0, 5).Select(i => new TestEntity { PartitionKey = "p", RowKey = i.ToString() }).ToList()));
            _table.Setup(t => t.SubmitTransactionAsync(It.IsAny<IEnumerable<TableTransactionAction>>(), It.IsAny<CancellationToken>()))
                .Callback<IEnumerable<TableTransactionAction>, CancellationToken>((a, _) => submitted.Add(a.ToList()))
                .ReturnsAsync(StorageTestHelpers.Resp<IReadOnlyList<Response>>(new List<Response>()));

            var results = await _sut.DeleteBatchAsync<TestEntity>(string.Empty, e => e.PartitionKey == "p", 2);

            Assert.Equal(3, results.Count());
            Assert.Equal(new[] { 2, 2, 1 }, submitted.Select(s => s.Count));
            Assert.All(submitted.SelectMany(s => s), a => Assert.Equal(TableTransactionActionType.Delete, a.ActionType));
        }

        private static StorageTable<StorageTableOptions> Create(StorageTableOptions options, StorageAccountOptions account)
        {
            return new StorageTable<StorageTableOptions>(
                StorageTestHelpers.Monitor(options).Object,
                StorageTestHelpers.Monitor(account).Object,
                NullLogger<StorageTable<StorageTableOptions>>.Instance);
        }
    }
}
