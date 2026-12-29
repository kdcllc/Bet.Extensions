using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

using Microsoft.Extensions.Primitives;

using Xunit;

namespace Bet.Extensions.UnitTest.Core
{
    public class PrimitivesTests
    {
        [Fact]
        public async Task AsyncLock_Serializes_Access_And_Releases()
        {
            using var asyncLock = new AsyncLock();
            var first = await asyncLock.LockAsync();

            var second = asyncLock.LockAsync();
            Assert.False(second.IsCompleted);

            first.Dispose();
            var release = await second.WaitAsync(TimeSpan.FromSeconds(5));
            release.Dispose();

            using (await asyncLock.LockAsync())
            {
            }
        }

        [Fact]
        public async Task AsyncLock_Cancelled_While_Waiting_Throws()
        {
            using var asyncLock = new AsyncLock();
            using var held = await asyncLock.LockAsync();
            using var cts = new CancellationTokenSource();

            var waiting = asyncLock.LockAsync(cts.Token);
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        }

        [Fact]
        public void AsyncLock_Dispose_Twice_Is_Safe()
        {
            var asyncLock = new AsyncLock();
            asyncLock.Dispose();
            asyncLock.Dispose();
            Assert.Throws<ObjectDisposedException>(() => { _ = asyncLock.LockAsync(); });
        }

        [Fact]
        public async Task AsyncExpiringLazy_Caches_Until_Expired_Then_Refreshes()
        {
            var calls = 0;
            var lazy = new AsyncExpiringLazy<string>(_ =>
            {
                calls++;
                return Task.FromResult(new AsyncExpirationValue<string>
                {
                    Result = "v" + calls,
                    ValidUntil = DateTimeOffset.UtcNow.AddMilliseconds(300),
                });
            });

            Assert.False(await lazy.IsValueCreated());
            Assert.Equal("v1", await lazy.Value());
            Assert.Equal("v1", await lazy.Value());
            Assert.Equal(1, calls);
            Assert.True(await lazy.IsValueCreated());

            await Task.Delay(400);

            Assert.False(await lazy.IsValueCreated());
            Assert.Equal("v2", await lazy.Value());
            Assert.Equal(2, calls);
        }

        [Fact]
        public async Task AsyncExpiringLazy_Invalidate_Forces_Refresh_And_Passes_Previous_Value()
        {
            var seen = new List<string>();
            var calls = 0;
            var lazy = new AsyncExpiringLazy<string>(prev =>
            {
                seen.Add(prev.Result);
                return Task.FromResult(new AsyncExpirationValue<string>
                {
                    Result = "v" + (++calls),
                    ValidUntil = DateTimeOffset.UtcNow.AddMinutes(5),
                });
            });

            await lazy.Value();
            await lazy.Invalidate();
            Assert.False(await lazy.IsValueCreated());
            Assert.Equal("v2", await lazy.Value());
            Assert.Equal(new string[] { null, null }, seen);
        }

        [Fact]
        public void AsyncExpiringLazy_Null_Provider_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new AsyncExpiringLazy<string>(null));
        }

        [Fact]
        public async Task AsyncExpiringLazy_Expired_Provider_Result_Is_Not_Cached()
        {
            var calls = 0;
            var lazy = new AsyncExpiringLazy<string>(_ =>
            {
                calls++;
                return Task.FromResult(new AsyncExpirationValue<string> { Result = "x", ValidUntil = DateTimeOffset.UtcNow.AddMinutes(-1) });
            });

            await lazy.Value();
            await lazy.Value();

            Assert.Equal(2, calls);
        }

        [Fact]
        public async Task AsyncFunc_Invokes_Sync_Async_And_Default()
        {
            Assert.Equal(5, await new AsyncFunc<int>(() => 5).Invoke());
            Assert.Equal("a", await new AsyncFunc<string>(() => Task.FromResult("a")).Invoke());
            Assert.Null(await new AsyncFunc<string>((Func<string>)null).Invoke());
            Assert.Null(await new AsyncFunc<string>((Func<Task<string>>)null).Invoke());
        }

        [Fact]
        public async Task ActionOrAsyncFunc_Invokes_Sync_And_Async()
        {
            var count = 0;
            await new ActionOrAsyncFunc(() => count++).Invoke();
            await new ActionOrAsyncFunc(async () =>
            {
                await Task.Yield();
                count += 10;
            }).Invoke();
            await new ActionOrAsyncFunc((Action)null).Invoke();
            await new ActionOrAsyncFunc((Func<Task>)null).Invoke();

            Assert.Equal(11, count);
        }

        [Fact]
        public void ReloadToken_Signals_Callbacks_On_Reload()
        {
            var token = new ReloadToken();
            object received = null;

            Assert.True(token.ActiveChangeCallbacks);
            Assert.False(token.HasChanged);

            using var reg = token.RegisterChangeCallback(s => received = s, "state");
            token.OnReload();

            Assert.True(token.HasChanged);
            Assert.Equal("state", received);
        }

        [Fact]
        public async Task ChannelReader_Merge_Combines_All_Inputs()
        {
            var a = Channel.CreateUnbounded<int>();
            var b = Channel.CreateUnbounded<int>();
            await a.Writer.WriteAsync(1);
            await a.Writer.WriteAsync(2);
            await b.Writer.WriteAsync(3);
            a.Writer.Complete();
            b.Writer.Complete();

            var merged = ChannelReaderExtensions.Merge(a.Reader, b.Reader);
            var items = await ReadAll(merged);

            Assert.Equal(new[] { 1, 2, 3 }, items.OrderBy(i => i));
        }

        [Fact]
        public async Task ChannelReader_Split_Distributes_Round_Robin()
        {
            var source = Channel.CreateUnbounded<int>();
            for (var i = 0; i < 6; i++)
            {
                await source.Writer.WriteAsync(i);
            }

            source.Writer.Complete();

            var outputs = ChannelReaderExtensions.Split(source.Reader, 3);

            Assert.Equal(3, outputs.Count);
            Assert.Equal(new[] { 0, 3 }, await ReadAll(outputs[0]));
            Assert.Equal(new[] { 1, 4 }, await ReadAll(outputs[1]));
            Assert.Equal(new[] { 2, 5 }, await ReadAll(outputs[2]));
        }

        private static async Task<List<T>> ReadAll<T>(ChannelReader<T> reader)
        {
            var result = new List<T>();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (await reader.WaitToReadAsync(cts.Token))
            {
                result.Add(await reader.ReadAsync(cts.Token));
            }

            return result;
        }
    }
}
