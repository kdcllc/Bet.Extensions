using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;

using Bet.Extensions.AzureStorage.Options;

using Microsoft.Azure.Cosmos.Table;
using Microsoft.Azure.Storage.Blob;
using Microsoft.Azure.Storage.Queue;
using Microsoft.Extensions.Options;

using Moq;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    /// <summary>
    /// Test entity used by the table tests.
    /// </summary>
    public class TestEntity : TableEntity
    {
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

        public static Uri BlobUri(string path) => new Uri("http://127.0.0.1:10000/devstoreaccount1/" + path);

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

        public static BlobResultSegment BlobSegment(IEnumerable<IListBlobItem> items, BlobContinuationToken? token)
        {
            return (BlobResultSegment)Activator.CreateInstance(
                typeof(BlobResultSegment),
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new object?[] { items, token },
                null)!;
        }

        public static TableQuerySegment<T> TableSegment<T>(List<T> items, TableContinuationToken? token)
            where T : ITableEntity, new()
        {
            var segment = (TableQuerySegment<T>)Activator.CreateInstance(
                typeof(TableQuerySegment<T>),
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new object[] { items },
                null)!;

            var setter = typeof(TableQuerySegment<T>).GetProperty("ContinuationToken")!.GetSetMethod(true)!;
            setter.Invoke(segment, new object?[] { token });

            return segment;
        }

        public static Mock<CloudBlockBlob> Blob(string path)
        {
            var blob = new Mock<CloudBlockBlob>(BlobUri(path));
            blob.Setup(b => b.Name).Returns(path.Substring(path.IndexOf('/') + 1));
            return blob;
        }

        public static Mock<CloudBlobContainer> Container()
        {
            return new Mock<CloudBlobContainer>(BlobUri("container"));
        }

        public static Mock<CloudQueue> Queue()
        {
            return new Mock<CloudQueue>(new Uri("http://127.0.0.1:10001/devstoreaccount1/queue"));
        }

        public static Mock<CloudTable> Table()
        {
            return new Mock<CloudTable>(
                new Uri("http://127.0.0.1:10002/devstoreaccount1/tbl"),
                new TableClientConfiguration());
        }

        public static Task<T> Done<T>(T value) => Task.FromResult(value);
    }
}
