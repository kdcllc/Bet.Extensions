using System;
using System.IO;
using System.Threading.Tasks;

using Xunit;

namespace Bet.Extensions.UnitTest.Core
{
    public class StreamExtensionsTests
    {
        [Fact]
        public async Task ToByteArrayAsync_Reads_All_Bytes_From_Short_Read_Stream()
        {
            var data = new byte[100];
            new Random(1).NextBytes(data);
            using var stream = new OneByteStream(data);

            var result = await stream.ToByteArrayAsync();

            Assert.Equal(data, result);
        }

        private sealed class OneByteStream : MemoryStream
        {
            public OneByteStream(byte[] data)
                : base(data)
            {
            }

            public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, System.Threading.CancellationToken cancellationToken)
                => base.ReadAsync(buffer, offset, Math.Min(count, 1), cancellationToken);
        }
    }
}
