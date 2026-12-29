using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Bet.Extensions.LetsEncrypt
{
    internal static class FileCompat
    {
        public static Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
#if NETSTANDARD2_0
            => Run(cancellationToken, () => File.ReadAllText(path));
#else
            => File.ReadAllTextAsync(path, cancellationToken);
#endif

        public static Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
#if NETSTANDARD2_0
            => Run(cancellationToken, () => File.ReadAllBytes(path));
#else
            => File.ReadAllBytesAsync(path, cancellationToken);
#endif

        public static Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken = default)
        {
#if NETSTANDARD2_0
            return Run(cancellationToken, () =>
            {
                File.WriteAllText(path, contents);
                return true;
            });
#else
            return File.WriteAllTextAsync(path, contents, cancellationToken);
#endif
        }

        public static Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
        {
#if NETSTANDARD2_0
            return Run(cancellationToken, () =>
            {
                File.WriteAllBytes(path, bytes);
                return true;
            });
#else
            return File.WriteAllBytesAsync(path, bytes, cancellationToken);
#endif
        }

#if NETSTANDARD2_0
        // Cooperative cancellation: checked before and after the synchronous IO.
        private static Task<T> Run<T>(CancellationToken cancellationToken, Func<T> io)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = io();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(result);
        }
#endif
    }
}
