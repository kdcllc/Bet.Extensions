using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.Data.Tables;

using Bet.Extensions.AzureStorage;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class StorageTableExtensionsTests
    {
        private readonly Mock<TableClient> _table = StorageTestHelpers.Table();

        [Theory]
        [InlineData("", "r")]
        [InlineData(" ", "r")]
        [InlineData("p", "")]
        [InlineData("p", "  ")]
        public async Task GetEntityAsync_Rejects_Blank_Keys(string pk, string? rk)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => _table.Object.GetEntityAsync<TestEntity>(pk, rk!, CancellationToken.None));
        }

        [Fact]
        public async Task GetEntityAsync_Returns_Retrieved_Entity()
        {
            var entity = new TestEntity { PartitionKey = "p", RowKey = "r" };
            _table.Setup(t => t.GetEntityIfExistsAsync<TestEntity>("p", "r", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Nullable(entity));

            Assert.Same(entity, await _table.Object.GetEntityAsync<TestEntity>("p", "r", CancellationToken.None));
        }

        [Fact]
        public async Task ExecuteQueryAsync_Follows_Continuation_Pages()
        {
            _table.Setup(t => t.QueryAsync<TestEntity>("f", null, null, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<TestEntity>(
                    new[] { new TestEntity { RowKey = "1" } },
                    new[] { new TestEntity { RowKey = "2" } },
                    new[] { new TestEntity { RowKey = "3" } }));

            var result = await _table.Object.ExecuteQueryAsync<TestEntity>("f");

            Assert.Equal(new[] { "1", "2", "3" }, result.Select(r => r.RowKey));
        }

        [Fact]
        public async Task ExecuteQueryAsync_Stops_When_MaxResults_Reached()
        {
            _table.Setup(t => t.QueryAsync<TestEntity>("f", null, null, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<TestEntity>(
                    new[] { new TestEntity { RowKey = "1" }, new TestEntity { RowKey = "2" } },
                    new[] { new TestEntity { RowKey = "3" } }));

            var result = await _table.Object.ExecuteQueryAsync<TestEntity>("f", 2);

            Assert.Equal(2, result.Count);
        }

        [Fact]
        public async Task ForEachQueryResultAsync_Stops_When_Cancelled()
        {
            _table.Setup(t => t.QueryAsync<TestEntity>("f", null, null, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<TestEntity>(
                    new[] { new TestEntity { RowKey = "1" }, new TestEntity { RowKey = "2" } },
                    new[] { new TestEntity { RowKey = "3" } }));
            using var cts = new CancellationTokenSource();

            var result = await _table.Object.ForEachQueryResultAsync<TestEntity>(
                "f",
                e =>
                {
                    cts.Cancel();
                    return e;
                },
                null,
                cts.Token);

            Assert.Equal("1", Assert.Single(result).RowKey);
        }

        [Fact]
        public async Task ExecuteQueryAsync_Expression_Overload_Collects_Results()
        {
            _table.Setup(t => t.QueryAsync<TestEntity>(It.IsAny<Expression<Func<TestEntity, bool>>>(), null, null, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<TestEntity>(new[] { new TestEntity { RowKey = "1" } }));

            var result = await _table.Object.ExecuteQueryAsync<TestEntity>(e => e.RowKey == "1");

            Assert.Single(result);
        }

        [Fact]
        public async Task ForEachQueryResultAsync_Transforms_Each_Result_Across_Pages()
        {
            _table.Setup(t => t.QueryAsync<TestEntity>("f", null, null, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<TestEntity>(
                    new[] { new TestEntity { RowKey = "1" } },
                    new[] { new TestEntity { RowKey = "2" } }));

            var result = await _table.Object.ForEachQueryResultAsync<TestEntity>(
                "f",
                e =>
                {
                    e.Value = "x" + e.RowKey;
                    return e;
                });

            Assert.Equal(new[] { "x1", "x2" }, result.Select(r => r.Value));
        }

        [Fact]
        public async Task ForEachQueryResultAsync_Bool_Stops_When_Callback_Returns_False()
        {
            _table.Setup(t => t.QueryAsync<TestEntity>("f", null, null, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<TestEntity>(
                    new[] { new TestEntity { RowKey = "1" }, new TestEntity { RowKey = "2" }, new TestEntity { RowKey = "3" } }));
            var seen = new List<string>();

            await _table.Object.ForEachQueryResultAsync<TestEntity>(
                "f",
                e =>
                {
                    seen.Add(e.RowKey);
                    return Task.FromResult(e.RowKey != "2");
                });

            Assert.Equal(new[] { "1", "2" }, seen);
        }

        [Fact]
        public async Task Insert_Operations_Call_Matching_Table_Operation_And_Return_Entity()
        {
            var entity = new TestEntity { PartitionKey = "p", RowKey = "r" };

            Assert.Same(entity, await _table.Object.InsertAsync(entity, CancellationToken.None));
            Assert.Same(entity, await _table.Object.InsertOrMergeAsync(entity, CancellationToken.None));
            Assert.Same(entity, await _table.Object.InsertOrReplaceAsync(entity, CancellationToken.None));

            _table.Verify(t => t.AddEntityAsync(entity, It.IsAny<CancellationToken>()), Times.Once);
            _table.Verify(t => t.UpsertEntityAsync(entity, TableUpdateMode.Merge, It.IsAny<CancellationToken>()), Times.Once);
            _table.Verify(t => t.UpsertEntityAsync(entity, TableUpdateMode.Replace, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Insert_Operations_Reject_Null_Entity()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() => _table.Object.InsertAsync<TestEntity>(null!, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentNullException>(() => _table.Object.InsertOrMergeAsync<TestEntity>(null!, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentNullException>(() => _table.Object.InsertOrReplaceAsync<TestEntity>(null!, CancellationToken.None));
        }

        [Fact]
        public async Task SubmitBatchAsync_Caps_Batch_Size_At_100()
        {
            var sizes = new List<int>();
            _table.Setup(t => t.SubmitTransactionAsync(It.IsAny<IEnumerable<TableTransactionAction>>(), It.IsAny<CancellationToken>()))
                .Callback<IEnumerable<TableTransactionAction>, CancellationToken>((a, _) => sizes.Add(a.Count()))
                .ReturnsAsync(StorageTestHelpers.Resp<IReadOnlyList<Response>>(new List<Response>()));
            var entities = Enumerable.Range(0, 150).Select(i => new TestEntity { PartitionKey = "p", RowKey = i.ToString() }).ToList();

            await _table.Object.SubmitBatchAsync(entities, TableTransactionActionType.UpsertMerge, 500, CancellationToken.None);

            Assert.Equal(new[] { 100, 50 }, sizes);
        }

        [Fact]
        public async Task DeleteAsync_Deletes_By_Keys()
        {
            var entity = new TestEntity { PartitionKey = "p", RowKey = "r" };

            await _table.Object.DeleteAsync(entity, CancellationToken.None);

            _table.Verify(t => t.DeleteEntityAsync("p", "r", ETag.All, It.IsAny<CancellationToken>()), Times.Once);
            await Assert.ThrowsAsync<ArgumentNullException>(() => _table.Object.DeleteAsync(null!, CancellationToken.None));
        }
    }
}
