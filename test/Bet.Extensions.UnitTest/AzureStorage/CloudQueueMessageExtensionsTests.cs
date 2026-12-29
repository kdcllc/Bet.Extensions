using Bet.Extensions.AzureStorage;

using Microsoft.Azure.Storage.Queue;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class CloudQueueMessageExtensionsTests
    {
        [Fact]
        public void Convert_Object_To_Message_Serializes_As_Json()
        {
            var message = new TestPayload { Name = "a", Count = 2 }.Convert();

            Assert.Equal("{\"Name\":\"a\",\"Count\":2}", message.AsString);
        }

        [Fact]
        public void Convert_Message_To_Object_Roundtrips()
        {
            var message = new CloudQueueMessage("{\"Name\":\"x\",\"Count\":7}");

            var payload = message.Convert<TestPayload>();

            Assert.Equal("x", payload.Name);
            Assert.Equal(7, payload.Count);
        }

        [Fact]
        public void Convert_Roundtrip_Preserves_Values()
        {
            var original = new TestPayload { Name = "round", Count = 99 };

            var result = original.Convert().Convert<TestPayload>();

            Assert.Equal(original.Name, result.Name);
            Assert.Equal(original.Count, result.Count);
        }

        [Fact]
        public void Convert_Null_Json_Message_Returns_Null()
        {
            var message = new CloudQueueMessage("null");

            Assert.Null(message.Convert<TestPayload>());
        }
    }
}
