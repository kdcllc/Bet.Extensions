using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;

using Azure;
using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;

using Bet.Extensions.AzureStorage.Options;

using Microsoft.Extensions.Options;

using Moq;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    /// <summary>
    /// Test entity used by the table tests.
    /// </summary>
    public class TestEntity : ITableEntity
    {
        public string PartitionKey { get; set; } = string.Empty;

        public string RowKey { get; set; } = string.Empty;

        public DateTimeOffset? Timestamp { get; set; }

        public ETag ETag { get; set; }

        public string Value { get; set; } = string.Empty;
    }

    /// <summary>
    /// Test payload used by the queue and blob tests.
    /// </summary>
    public class TestPayload
    {
        public string Name { get; set; } = string.Empty;

        public int Count { get; set; }
    }

    internal static class StorageTestHelpers
    {
        public const string DevConnectionString = "UseDevelopmentStorage=true";

        public static Mock<IOptionsMonitor<T>> Monitor<T>(T options)
            where T : class
        {
            var mock = new Mock<IOptionsMonitor<T>>();
            mock.Setup(m => m.Get(It.IsAny<string>())).Returns(options);
            return mock;
        }

        public static Mock<IOptionsFactory<StorageAccountOptions>> AccountFactory(StorageAccountOptions? options = null)
        {
            var mock = new Mock<IOptionsFactory<StorageAccountOptions>>();
            mock.Setup(m => m.Create(It.IsAny<string>())).Returns(options ?? new StorageAccountOptions());
            return mock;
        }

        public static void Inject<TValue>(object target, string field, string key, TValue value)
        {
            var info = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!;
            var dict = (ConcurrentDictionary<string, TValue>)info.GetValue(target)!;
            dict[key] = value;
        }

        /// <summary>
        /// Builds account options whose Azure clients are mocks (no network).
        /// </summary>
        public static StorageAccountOptions AccountOptions(Mock<StorageAccountClients> clients)
        {
            return new StorageAccountOptions
            {
                Account = new Lazy<Task<StorageAccountClients>>(() => Task.FromResult(clients.Object)),
            };
        }

        public static Response RawResponse(int status = 200)
        {
            var response = new Mock<Response>();
            response.SetupGet(r => r.Status).Returns(status);
            return response.Object;
        }

        public static Response<T> Resp<T>(T value, int status = 200) => Response.FromValue(value, RawResponse(status));

        public static NullableResponse<T> Nullable<T>(T? value)
            where T : class
        {
            var mock = new Mock<NullableResponse<T>>();
            mock.SetupGet(r => r.HasValue).Returns(value != null);
            mock.SetupGet(r => r.Value).Returns(value!);
            mock.Setup(r => r.GetRawResponse()).Returns(RawResponse());
            return mock.Object;
        }

        public static Mock<BlobClient> Blob(string name)
        {
            var blob = new Mock<BlobClient>();
            blob.SetupGet(b => b.Name).Returns(name);
            return blob;
        }

        public static Mock<BlobContainerClient> Container() => new Mock<BlobContainerClient>();

        public static Mock<QueueClient> Queue() => new Mock<QueueClient>();

        public static Mock<TableClient> Table() => new Mock<TableClient>();

        public static AsyncPageable<T> AsyncPages<T>(params IReadOnlyList<T>[] pages)
            where T : notnull
        {
            var list = new List<Page<T>>();
            for (var i = 0; i < pages.Length; i++)
            {
                list.Add(Page<T>.FromValues(pages[i], i < pages.Length - 1 ? "next" + i : null, RawResponse()));
            }

            return AsyncPageable<T>.FromPages(list);
        }

        public static Pageable<T> Pages<T>(params IReadOnlyList<T>[] pages)
            where T : notnull
        {
            var list = new List<Page<T>>();
            for (var i = 0; i < pages.Length; i++)
            {
                list.Add(Page<T>.FromValues(pages[i], i < pages.Length - 1 ? "next" + i : null, RawResponse()));
            }

            return Pageable<T>.FromPages(list);
        }

        public static Task<T> Done<T>(T value) => Task.FromResult(value);
    }
}
