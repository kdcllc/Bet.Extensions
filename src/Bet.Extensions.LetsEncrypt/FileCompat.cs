using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Bet.Extensions.LetsEncrypt
{
    internal static class FileCompat
    {
        public static Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
#if NETSTANDARD2_0
            => Task.FromResult(File.ReadAllText(path));
#else
            => File.ReadAllTextAsync(path, cancellationToken);
#endif

        public static Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
#if NETSTANDARD2_0
            => Task.FromResult(File.ReadAllBytes(path));
#else
            => File.ReadAllBytesAsync(path, cancellationToken);
#endif

        public static Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken = default)
        {
#if NETSTANDARD2_0
            File.WriteAllText(path, contents);
            return Task.CompletedTask;
#else
            return File.WriteAllTextAsync(path, contents, cancellationToken);
#endif
        }

        public static Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
        {
#if NETSTANDARD2_0
            File.WriteAllBytes(path, bytes);
            return Task.CompletedTask;
#else
            return File.WriteAllBytesAsync(path, bytes, cancellationToken);
#endif
        }
    }
}
