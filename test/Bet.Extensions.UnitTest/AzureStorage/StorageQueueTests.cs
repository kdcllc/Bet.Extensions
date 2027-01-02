using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class StorageQueueTests
    {
        private readonly Mock<QueueClient> _queue = StorageTestHelpers.Queue();
        private readonly StorageQueue<StorageQueueOptions> _sut;
        private readonly TimeSpan _defaultVisibility = TimeSpan.FromSeconds(45);

        public StorageQueueTests()
        {
            _sut = Create(new StorageQueueOptions { QueueName = "q", VisibilityTimeout = _defaultVisibility }, new StorageAccountOptions());
            StorageTestHelpers.Inject<Lazy<Task<QueueClient>>>(
                _sut,
                "_namedQueues",
                string.Empty,
                new Lazy<Task<QueueClient>>(() => Task.FromResult(_queue.Object)));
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
        public async Task GetNamedQueue_Without_Account_Throws_And_Is_Cached()
        {
            var sut = Create(new StorageQueueOptions { QueueName = "q" }, new StorageAccountOptions());

            var lazy = sut.GetNamedQueue("x");

            await Assert.ThrowsAsync<NullReferenceException>(() => lazy.Value);
            Assert.Same(lazy, sut.GetNamedQueue("x"));
        }

        [Fact]
        public async Task GetNamedQueue_Creates_Queue_From_Account_Clients()
        {
            var clients = new Mock<StorageAccountClients>();
            clients.Setup(c => c.GetQueueClient("myqueue")).Returns(_queue.Object);
            _queue.Setup(q => q.CreateIfNotExistsAsync(null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.RawResponse(201));
            var sut = Create(new StorageQueueOptions { QueueName = "myqueue" }, StorageTestHelpers.AccountOptions(clients));

            var queue = await sut.GetNamedQueue("n").Value;

            Assert.Same(_queue.Object, queue);
            _queue.Verify(q => q.CreateIfNotExistsAsync(null, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task SendAsync_Message_Adds_It_To_Queue()
        {
            var message = BinaryData.FromString("hi");

            await _sut.SendAsync(message);

            _queue.Verify(q => q.SendMessageAsync(message, null, null, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task SendAsync_Generic_Serializes_Object_To_Json()
        {
            BinaryData? sent = null;
            _queue.Setup(q => q.SendMessageAsync(It.IsAny<BinaryData>(), null, null, It.IsAny<CancellationToken>()))
                .Callback<BinaryData, TimeSpan?, TimeSpan?, CancellationToken>((m, _, __, ___) => sent = m)
                .ReturnsAsync((Azure.Response<SendReceipt>)null!);

            await _sut.SendAsync(new TestPayload { Name = "n", Count = 1 });

            Assert.Equal("{\"Name\":\"n\",\"Count\":1}", sent!.ToString());
        }

        [Fact]
        public async Task SendAsync_Generic_Passes_Through_BinaryData()
        {
            var message = BinaryData.FromString("raw");

            await _sut.SendAsync<BinaryData>(message);

            _queue.Verify(q => q.SendMessageAsync(message, null, null, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task SendAsync_Rejects_Null()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.SendAsync(string.Empty, (BinaryData)null!));
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.SendAsync<TestPayload>(string.Empty, null!));
        }

        [Fact]
        public async Task GetAsync_Uses_Option_Visibility_And_Does_Not_Delete_By_Default()
        {
            var message = Msg("m");
            _queue.Setup(q => q.ReceiveMessageAsync(_defaultVisibility, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(message));

            var result = await _sut.GetAsync();

            Assert.Same(message, result);
            _queue.Verify(q => q.DeleteMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetAsync_Explicit_Visibility_Overrides_Option_And_Deletes()
        {
            var message = Msg("m");
            var visibility = TimeSpan.FromSeconds(5);
            _queue.Setup(q => q.ReceiveMessageAsync(visibility, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(message));

            var result = await _sut.GetAsync(true, visibility);

            Assert.Same(message, result);
            _queue.Verify(q => q.DeleteMessageAsync(message.MessageId, message.PopReceipt, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetAsync_Returns_Null_And_Skips_Delete_When_Queue_Empty()
        {
            _queue.Setup(q => q.ReceiveMessageAsync(It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp((QueueMessage)null!));

            Assert.Null(await _sut.GetAsync(true));
            _queue.Verify(q => q.DeleteMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetAsync_Generic_Deserializes_And_Deletes_By_Default()
        {
            var message = Msg("{\"Name\":\"q\",\"Count\":5}");
            _queue.Setup(q => q.ReceiveMessageAsync(It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(message));

            var result = await _sut.GetAsync<TestPayload>();

            Assert.Equal("q", result.Name);
            Assert.Equal(5, result.Count);
            _queue.Verify(q => q.DeleteMessageAsync(message.MessageId, message.PopReceipt, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetAsync_Generic_Returns_Default_When_Queue_Empty()
        {
            _queue.Setup(q => q.ReceiveMessageAsync(It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp((QueueMessage)null!));

            Assert.Null(await _sut.GetAsync<TestPayload>());
        }

        [Fact]
        public async Task GetManyAsync_Normalizes_Count_And_Deletes_Each_Message()
        {
            var m1 = Msg("1");
            var m2 = Msg("2");
            _queue.Setup(q => q.ReceiveMessagesAsync(1, _defaultVisibility, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(new[] { m1, m2 }));

            var result = (await _sut.GetManyAsync(0, true)) !.ToList();

            Assert.Equal(new[] { m1, m2 }, result);
            _queue.Verify(q => q.DeleteMessageAsync(m1.MessageId, m1.PopReceipt, It.IsAny<CancellationToken>()), Times.Once);
            _queue.Verify(q => q.DeleteMessageAsync(m2.MessageId, m2.PopReceipt, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetManyAsync_Without_Delete_Keeps_Messages()
        {
            _queue.Setup(q => q.ReceiveMessagesAsync(3, It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(new[] { Msg("1") }));

            var result = await _sut.GetManyAsync(3);

            Assert.Single(result!);
            _queue.Verify(q => q.DeleteMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetManyAsync_Generic_Deserializes_All_Messages()
        {
            _queue.Setup(q => q.ReceiveMessagesAsync(2, It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(new[]
                {
                    Msg("{\"Name\":\"a\",\"Count\":1}"),
                    Msg("{\"Name\":\"b\",\"Count\":2}"),
                }));

            var result = (await _sut.GetManyAsync<TestPayload>(2)) !.ToList();

            Assert.Equal(new[] { "a", "b" }, result.Select(r => r.Name));
        }

        [Fact]
        public async Task DeleteAsync_Deletes_Message_And_Rejects_Null()
        {
            var message = Msg("x");

            await _sut.DeleteAsync(message);

            _queue.Verify(q => q.DeleteMessageAsync(message.MessageId, message.PopReceipt, It.IsAny<CancellationToken>()), Times.Once);
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.DeleteAsync(string.Empty, null!));
        }

        [Fact]
        public async Task ClearAsync_Clears_Queue()
        {
            await _sut.ClearAsync();

            _queue.Verify(q => q.ClearMessagesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task PeekAsync_Returns_Peeked_Messages()
        {
            var peeked = new[] { QueuesModelFactory.PeekedMessage("id", "p", 0) };
            _queue.Setup(q => q.PeekMessagesAsync(2, It.IsAny<CancellationToken>())).ReturnsAsync(StorageTestHelpers.Resp(peeked));

            Assert.Equal(peeked, await _sut.PeekAsync(2));
        }

        [Fact]
        public async Task PeekAsync_Generic_Deserializes_Messages()
        {
            _queue.Setup(q => q.PeekMessagesAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(new[] { QueuesModelFactory.PeekedMessage("id", "{\"Name\":\"peek\",\"Count\":0}", 0) }));

            var result = (await _sut.PeekAsync<TestPayload>()) !.ToList();

            Assert.Equal("peek", Assert.Single(result).Name);
        }

        [Fact]
        public async Task DeleteQueueAsync_Deletes_Queue()
        {
            await _sut.DeleteQueueAsync();

            _queue.Verify(q => q.DeleteAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        private static QueueMessage Msg(string body)
        {
            return QueuesModelFactory.QueueMessage(Guid.NewGuid().ToString(), "pop-" + Guid.NewGuid(), body, 1);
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
