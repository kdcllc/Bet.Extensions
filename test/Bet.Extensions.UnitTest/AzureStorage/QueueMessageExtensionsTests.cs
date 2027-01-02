using System;

using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;

using Bet.Extensions.AzureStorage;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class QueueMessageExtensionsTests
    {
        [Fact]
        public void Convert_Object_To_Message_Serializes_As_Json()
        {
            var message = new TestPayload { Name = "a", Count = 2 }.Convert();

            Assert.Equal("{\"Name\":\"a\",\"Count\":2}", message.ToString());
        }

        [Fact]
        public void Convert_QueueMessage_To_Object_Roundtrips()
        {
            var message = QueuesModelFactory.QueueMessage("id", "pop", "{\"Name\":\"x\",\"Count\":7}", 1);

            var payload = message.Convert<TestPayload>();

            Assert.Equal("x", payload!.Name);
            Assert.Equal(7, payload!.Count);
        }

        [Fact]
        public void Convert_PeekedMessage_To_Object()
        {
            var message = QueuesModelFactory.PeekedMessage("id", "{\"Name\":\"p\",\"Count\":1}", 0);

            Assert.Equal("p", message.Convert<TestPayload>() !.Name);
        }

        [Fact]
        public void Convert_Roundtrip_Preserves_Values()
        {
            var original = new TestPayload { Name = "round", Count = 99 };

            var result = original.Convert().Convert<TestPayload>();

            Assert.Equal(original.Name, result!.Name);
            Assert.Equal(original.Count, result!.Count);
        }

        [Fact]
        public void Convert_Null_Json_Message_Returns_Null()
        {
            var message = QueuesModelFactory.QueueMessage("id", "pop", "null", 1);

            Assert.Null(message.Convert<TestPayload>());
        }

        [Fact]
        public void Convert_Rejects_Null_Messages()
        {
            Assert.Throws<ArgumentNullException>(() => ((Azure.Storage.Queues.Models.QueueMessage)null!).Convert<TestPayload>());
            Assert.Throws<ArgumentNullException>(() => ((BinaryData)null!).Convert<TestPayload>());
        }
    }
}
