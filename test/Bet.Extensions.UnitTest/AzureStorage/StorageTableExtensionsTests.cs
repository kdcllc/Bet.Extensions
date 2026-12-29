using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.AzureStorage;

using Microsoft.Azure.Cosmos.Table;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class StorageTableExtensionsTests
    {
        private readonly Mock<CloudTable> _table = StorageTestHelpers.Table();

        [Theory]
        [InlineData("", "r")]
        [InlineData(" ", "r")]
        [InlineData("p", "")]
        [InlineData("p", null)]
        public async Task GetEntityAsync_Rejects_Blank_Keys(string pk, string? rk)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => _table.Object.GetEntityAsync<TestEntity>(pk, rk!, CancellationToken.None));
        }

        [Fact]
        public async Task GetEntityAsync_Returns_Retrieved_Entity()
        {
            var entity = new TestEntity { PartitionKey = "p", RowKey = "r", Value = "v" };
            _table.Setup(t => t.ExecuteAsync(It.IsAny<TableOperation>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TableResult { Result = entity });

            var result = await _table.Object.GetEntityAsync<TestEntity>("p", "r", CancellationToken.None);

            Assert.Same(entity, result);
            _table.Verify(
                t => t.ExecuteAsync(It.Is<TableOperation>(o => o.OperationType == TableOperationType.Retrieve), It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task ExecuteAndGetResultAsync_Casts_Result()
        {
            _table.Setup(t => t.ExecuteAsync(It.IsAny<TableOperation>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TableResult { Result = "text" });

            var result = await _table.Object.ExecuteAndGetResultAsync<string>(TableOperation.Retrieve("p", "r"), CancellationToken.None);

            Assert.Equal("text", result);
        }

        [Fact]
        public async Task ExecuteQueryAsync_Follows_Continuation_Tokens()
        {
            var query = new TableQuery<TestEntity>();
            var e1 = new TestEntity { RowKey = "1" };
            var e2 = new TestEntity { RowKey = "2" };
            _table.SetupSequence(t => t.ExecuteQuerySegmentedAsync(query, It.IsAny<TableContinuationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { e1 }, new TableContinuationToken()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { e2 }, null));

            var result = await _table.Object.ExecuteQueryAsync(query);

            Assert.Equal(new[] { e1, e2 }, result);
        }

        [Fact]
        public async Task ExecuteQueryAsync_Stops_When_TakeCount_Reached()
        {
            var query = new TableQuery<TestEntity> { TakeCount = 1 };
            _table.Setup(t => t.ExecuteQuerySegmentedAsync(query, It.IsAny<TableContinuationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { new TestEntity() }, new TableContinuationToken()));

            var result = await _table.Object.ExecuteQueryAsync(query);

            Assert.Single(result);
            _table.Verify(t => t.ExecuteQuerySegmentedAsync(query, It.IsAny<TableContinuationToken>()), Times.Once);
        }

        [Fact]
        public async Task ExecuteQueryAsync_Stops_When_Cancelled()
        {
            var query = new TableQuery<TestEntity>();
            _table.Setup(t => t.ExecuteQuerySegmentedAsync(query, It.IsAny<TableContinuationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { new TestEntity() }, new TableContinuationToken()));
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var result = await _table.Object.ExecuteQueryAsync(query, cts.Token);

            Assert.Single(result);
        }

        [Fact]
        public async Task ForEachQueryResultAsync_Transforms_Each_Result_Across_Segments()
        {
            var query = new TableQuery<TestEntity>();
            _table.SetupSequence(t => t.ExecuteQuerySegmentedAsync(query, It.IsAny<TableContinuationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { new TestEntity { Value = "a" } }, new TableContinuationToken()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { new TestEntity { Value = "b" } }, null));

            var result = await _table.Object.ForEachQueryResultAsync(query, e =>
            {
                e.Value = e.Value.ToUpperInvariant();
                return e;
            });

            Assert.Equal(new[] { "A", "B" }, result.Select(r => r.Value));
        }

        [Fact]
        public async Task ForEachQueryResultAsync_Async_Returns_Final_Token_And_Processes_All()
        {
            var query = new TableQuery<TestEntity>();
            var seen = new List<string>();
            _table.Setup(t => t.ExecuteQuerySegmentedAsync(query, It.IsAny<TableContinuationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { new TestEntity { Value = "x" }, new TestEntity { Value = "y" } }, null));

            var token = await _table.Object.ForEachQueryResultAsync(
                query,
                new TableContinuationToken(),
                e =>
                {
                    seen.Add(e.Value);
                    return Task.CompletedTask;
                });

            Assert.Null(token);
            Assert.Equal(new[] { "x", "y" }, seen);
        }

        [Fact]
        public async Task Query_ForEachQueryResultAsync_Processes_Segments()
        {
            var query = new Mock<TableQuery<TestEntity>>();
            query.Setup(q => q.ExecuteSegmentedAsync(It.IsAny<TableContinuationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { new TestEntity { Value = "q" } }, null));
            var seen = new List<string>();

            await query.Object.ForEachQueryResultAsync((Func<TestEntity, Task>)(e =>
            {
                seen.Add(e.Value);
                return Task.CompletedTask;
            }));

            Assert.Equal(new[] { "q" }, seen);
        }

        [Fact]
        public async Task Query_ForEachQueryResultAsync_Bool_Stops_Segment_When_Callback_Returns_False()
        {
            var query = new Mock<TableQuery<TestEntity>>();
            query.Setup(q => q.ExecuteSegmentedAsync(It.IsAny<TableContinuationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(
                    new List<TestEntity> { new TestEntity { Value = "1" }, new TestEntity { Value = "2" } },
                    null));
            var seen = new List<string>();

            await query.Object.ForEachQueryResultAsync((Func<TestEntity, Task<bool>>)(e =>
            {
                seen.Add(e.Value);
                return Task.FromResult(false);
            }));

            Assert.Equal(new[] { "1" }, seen);
        }

        [Fact]
        public async Task Query_ExecuteQueryAsync_Collects_Results()
        {
            var query = new Mock<TableQuery<TestEntity>>();
            query.SetupSequence(q => q.ExecuteSegmentedAsync(It.IsAny<TableContinuationToken>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { new TestEntity { Value = "1" } }, new TableContinuationToken()))
                .ReturnsAsync(StorageTestHelpers.TableSegment(new List<TestEntity> { new TestEntity { Value = "2" } }, null));

            var result = await query.Object.ExecuteQueryAsync();

            Assert.Equal(new[] { "1", "2" }, result.Select(r => r.Value));
        }

        [Fact]
        public async Task Insert_Operations_Execute_Matching_Operation_And_Return_Entity()
        {
            var entity = new TestEntity { PartitionKey = "p", RowKey = "r" };
            var operations = new List<TableOperationType>();
            _table.Setup(t => t.ExecuteAsync(It.IsAny<TableOperation>(), It.IsAny<CancellationToken>()))
                .Callback<TableOperation, CancellationToken>((o, _) => operations.Add(o.OperationType))
                .ReturnsAsync(new TableResult { Result = entity });

            Assert.Same(entity, await _table.Object.InsertAsync(entity, CancellationToken.None));
            Assert.Same(entity, await _table.Object.InsertOrMergeAsync(entity, CancellationToken.None));
            Assert.Same(entity, await _table.Object.InsertOrReplaceAsync(entity, CancellationToken.None));

            Assert.Equal(
                new[] { TableOperationType.Insert, TableOperationType.InsertOrMerge, TableOperationType.InsertOrReplace },
                operations);
        }

        [Fact]
        public async Task Insert_Operations_Reject_Null_Entity()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() => _table.Object.InsertAsync<TestEntity>(null!, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentNullException>(() => _table.Object.InsertOrMergeAsync<TestEntity>(null!, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentNullException>(() => _table.Object.InsertOrReplaceAsync<TestEntity>(null!, CancellationToken.None));
        }

        [Fact]
        public async Task BatchInsertOrUpdateAsync_Builds_InsertOrMerge_Batch()
        {
            TableBatchOperation? captured = null;
            var expected = new TableBatchResult();
            _table.Setup(t => t.ExecuteBatchAsync(It.IsAny<TableBatchOperation>(), It.IsAny<CancellationToken>()))
                .Callback<TableBatchOperation, CancellationToken>((b, _) => captured = b)
                .ReturnsAsync(expected);

            var result = await _table.Object.BatchInsertOrUpdateAsync(
                new[] { new TestEntity { PartitionKey = "p", RowKey = "1" }, new TestEntity { PartitionKey = "p", RowKey = "2" } },
                CancellationToken.None);

            Assert.Same(expected, result);
            Assert.Equal(2, captured!.Count);
            Assert.All(captured, o => Assert.Equal(TableOperationType.InsertOrMerge, o.OperationType));
        }

        [Fact]
        public async Task DeleteAsync_Executes_Delete_Operation()
        {
            var entity = new TableEntity("p", "r") { ETag = "*" };
            TableOperation? captured = null;
            var expected = new TableResult();
            _table.Setup(t => t.ExecuteAsync(It.IsAny<TableOperation>(), It.IsAny<CancellationToken>()))
                .Callback<TableOperation, CancellationToken>((o, _) => captured = o)
                .ReturnsAsync(expected);

            var result = await _table.Object.DeleteAsync(entity, CancellationToken.None);

            Assert.Same(expected, result);
            Assert.Equal(TableOperationType.Delete, captured!.OperationType);
            Assert.Same(entity, captured.Entity);
        }
    }
}
