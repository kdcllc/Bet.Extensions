using System.Threading.Tasks;

namespace System.IO
{
    public static class StreamExtensions
    {
        /// <summary>
        /// Converts <see cref="Stream"/> into array of bytes.
        /// </summary>
        /// <param name="stream">The steam object.</param>
        /// <returns></returns>
        /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <c>null</c>.</exception>
        public static async Task<byte[]> ToByteArrayAsync(this Stream stream)
        {
            if (stream == null)
            {
                throw new ArgumentNullException(nameof(stream));
            }

            stream.Position = 0;
            var byteArray = new byte[stream.Length];
            await stream.ReadExactlyCompatAsync(byteArray).ConfigureAwait(false);
            return byteArray;
        }

        internal static void ReadExactlyCompat(this Stream stream, byte[] buffer)
        {
            var total = 0;
            while (total < buffer.Length)
            {
                var read = stream.Read(buffer, total, buffer.Length - total);
                if (read == 0)
                {
                    throw new EndOfStreamException();
                }

                total += read;
            }
        }

        internal static async Task ReadExactlyCompatAsync(this Stream stream, byte[] buffer)
        {
            var total = 0;
            while (total < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer, total, buffer.Length - total).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new EndOfStreamException();
                }

                total += read;
            }
        }
    }
}
