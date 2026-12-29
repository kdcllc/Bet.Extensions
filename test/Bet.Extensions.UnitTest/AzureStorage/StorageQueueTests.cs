using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;

using Microsoft.Azure.Storage.Queue;
using Microsoft.Extensions.Logging.Abstractions;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class StorageQueueTests
    {
        private readonly Mock<CloudQueue> _queue = StorageTestHelpers.Queue();
        private readonly StorageQueue<StorageQueueOptions> _sut;
        private readonly TimeSpan _defaultVisibility = TimeSpan.FromSeconds(45);

        public StorageQueueTests()
        {
            _sut = Create(new StorageQueueOptions { QueueName = "q", VisibilityTimeout = _defaultVisibility }, new StorageAccountOptions());
            StorageTestHelpers.Inject<Lazy<Task<CloudQueue>>>(
                _sut,
                "_namedQueues",
                string.Empty,
                new Lazy<Task<CloudQueue>>(() => Task.FromResult(_queue.Object)));
        }

        [Fact]
        public void Constructor_Rejects_Null_Dependencies()
        {
            var monitor = StorageTestHelpers.Monitor(new StorageQueueOptions()).Object;
            var factory = StorageTestHelpers.AccountFactory().Object;
            var logger = NullLogger<StorageQueue<StorageQueueOptions>>.Instance;

            Assert.Throws<ArgumentNullException>(() => new StorageQueue<StorageQueueOptions>(null!, factory, logger));
            Assert.Throws<ArgumentNullException>(() => new StorageQueue<StorageQueueOptions>(monitor, null!, logger));
            Assert.Throws<ArgumentNullException>(() => new StorageQueue<StorageQueueOptions>(monitor, factory, null!));
        }

        [Fact]
        public async Task GetNamedQueue_Without_CloudStorageAccount_Throws_And_Is_Cached()
        {
            var sut = Create(new StorageQueueOptions { QueueName = "q" }, new StorageAccountOptions());

            var lazy = sut.GetNamedQueue("x");

            await Assert.ThrowsAsync<NullReferenceException>(() => lazy.Value);
            Assert.Same(lazy, sut.GetNamedQueue("x"));
        }

        [Fact]
        public async Task SendAsync_Message_Adds_It_To_Queue()
        {
            var message = new CloudQueueMessage("hi");

            await _sut.SendAsync(message);

            _queue.Verify(q => q.AddMessageAsync(message, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task SendAsync_Generic_Serializes_Object_To_Json()
        {
            CloudQueueMessage? sent = null;
            _queue.Setup(q => q.AddMessageAsync(It.IsAny<CloudQueueMessage>(), It.IsAny<CancellationToken>()))
                .Callback<CloudQueueMessage, CancellationToken>((m, _) => sent = m)
                .Returns(Task.CompletedTask);

            await _sut.SendAsync(new TestPayload { Name = "n", Count = 1 });

            Assert.Equal("{\"Name\":\"n\",\"Count\":1}", sent!.AsString);
        }

        [Fact]
        public async Task SendAsync_Generic_Passes_Through_CloudQueueMessage()
        {
            var message = new CloudQueueMessage("raw");

            await _sut.SendAsync<CloudQueueMessage>(message);

            _queue.Verify(q => q.AddMessageAsync(message, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task SendAsync_Rejects_Null()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.SendAsync(string.Empty, (CloudQueueMessage)null!));
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.SendAsync<TestPayload>(string.Empty, null!));
        }

        [Fact]
        public async Task GetAsync_Uses_Option_Visibility_And_Does_Not_Delete_By_Default()
        {
            var message = new CloudQueueMessage("m");
            _queue.Setup(q => q.GetMessageAsync(_defaultVisibility, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(message);

            var result = await _sut.GetAsync();

            Assert.Same(message, result);
            _queue.Verify(q => q.DeleteMessageAsync(It.IsAny<CloudQueueMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetAsync_Explicit_Visibility_Overrides_Option_And_Deletes()
        {
            var message = new CloudQueueMessage("m");
            var visibility = TimeSpan.FromSeconds(5);
            _queue.Setup(q => q.GetMessageAsync(visibility, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(message);

            var result = await _sut.GetAsync(true, visibility);

            Assert.Same(message, result);
            _queue.Verify(q => q.DeleteMessageAsync(message, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetAsync_Returns_Null_And_Skips_Delete_When_Queue_Empty()
        {
            _queue.Setup(q => q.GetMessageAsync(It.IsAny<TimeSpan?>(), null, null, It.IsAny<CancellationToken>())).ReturnsAsync((CloudQueueMessage)null!);

            Assert.Null(await _sut.GetAsync(true));
            _queue.Verify(q => q.DeleteMessageAsync(It.IsAny<CloudQueueMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetAsync_Generic_Deserializes_And_Deletes_By_Default()
        {
            var message = new CloudQueueMessage("{\"Name\":\"q\",\"Count\":5}");
            _queue.Setup(q => q.GetMessageAsync(It.IsAny<TimeSpan?>(), null, null, It.IsAny<CancellationToken>())).ReturnsAsync(message);

            var result = await _sut.GetAsync<TestPayload>();

            Assert.Equal("q", result.Name);
            Assert.Equal(5, result.Count);
            _queue.Verify(q => q.DeleteMessageAsync(message, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetAsync_Generic_Returns_Default_When_Queue_Empty()
        {
            _queue.Setup(q => q.GetMessageAsync(It.IsAny<TimeSpan?>(), null, null, It.IsAny<CancellationToken>())).ReturnsAsync((CloudQueueMessage)null!);

            Assert.Null(await _sut.GetAsync<TestPayload>());
        }

        [Fact]
        public async Task GetManyAsync_Normalizes_Count_And_Deletes_Each_Message()
        {
            var m1 = new CloudQueueMessage("1");
            var m2 = new CloudQueueMessage("2");
            _queue.Setup(q => q.GetMessagesAsync(1, _defaultVisibility, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CloudQueueMessage> { m1, m2 });

            var result = (await _sut.GetManyAsync(0, true))!.ToList();

            Assert.Equal(new[] { m1, m2 }, result);
            _queue.Verify(q => q.DeleteMessageAsync(m1, It.IsAny<CancellationToken>()), Times.Once);
            _queue.Verify(q => q.DeleteMessageAsync(m2, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetManyAsync_Without_Delete_Keeps_Messages()
        {
            _queue.Setup(q => q.GetMessagesAsync(3, It.IsAny<TimeSpan?>(), null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CloudQueueMessage> { new CloudQueueMessage("1") });

            var result = await _sut.GetManyAsync(3);

            Assert.Single(result!);
            _queue.Verify(q => q.DeleteMessageAsync(It.IsAny<CloudQueueMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetManyAsync_Generic_Deserializes_All_Messages()
        {
            _queue.Setup(q => q.GetMessagesAsync(2, It.IsAny<TimeSpan?>(), null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CloudQueueMessage>
                {
                    new CloudQueueMessage("{\"Name\":\"a\",\"Count\":1}"),
                    new CloudQueueMessage("{\"Name\":\"b\",\"Count\":2}"),
                });

            var result = (await _sut.GetManyAsync<TestPayload>(2))!.ToList();

            Assert.Equal(new[] { "a", "b" }, result.Select(r => r.Name));
        }

        [Fact]
        public async Task DeleteAsync_Deletes_Message_And_Rejects_Null()
        {
            var message = new CloudQueueMessage("x");

            await _sut.DeleteAsync(message);

            _queue.Verify(q => q.DeleteMessageAsync(message, It.IsAny<CancellationToken>()), Times.Once);
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.DeleteAsync(string.Empty, null!));
        }

        [Fact]
        public async Task ClearAsync_Clears_Queue()
        {
            await _sut.ClearAsync();

            _queue.Verify(q => q.ClearAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task PeekAsync_Returns_Peeked_Messages()
        {
            var peeked = new List<CloudQueueMessage> { new CloudQueueMessage("p") };
            _queue.Setup(q => q.PeekMessagesAsync(2, It.IsAny<CancellationToken>())).ReturnsAsync(peeked);

            Assert.Equal(peeked, await _sut.PeekAsync(2));
        }

        [Fact]
        public async Task PeekAsync_Generic_Deserializes_Messages()
        {
            _queue.Setup(q => q.PeekMessagesAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CloudQueueMessage> { new CloudQueueMessage("{\"Name\":\"peek\",\"Count\":0}") });

            var result = (await _sut.PeekAsync<TestPayload>())!.ToList();

            Assert.Equal("peek", Assert.Single(result).Name);
        }

        [Fact]
        public async Task DeleteQueueAsync_Deletes_Queue()
        {
            await _sut.DeleteQueueAsync();

            _queue.Verify(q => q.DeleteAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        private static StorageQueue<StorageQueueOptions> Create(StorageQueueOptions options, StorageAccountOptions account)
        {
            return new StorageQueue<StorageQueueOptions>(
                StorageTestHelpers.Monitor(options).Object,
                StorageTestHelpers.AccountFactory(account).Object,
                NullLogger<StorageQueue<StorageQueueOptions>>.Instance);
        }
    }
}
