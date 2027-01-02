using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.AzureAppConfiguration;
using Bet.Extensions.AzureAppConfiguration.Options;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.AzureAppConfiguration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureAppConfig
{
    public class AzureAppConfigWorkerTests
    {
        [Fact]
        public void Ctor_Throws_When_Configuration_Is_Not_A_Root()
        {
            var ex = Assert.Throws<InvalidOperationException>(() => new AzureAppConfigurationWorker(
                Monitor(TimeSpan.FromSeconds(1)),
                new Mock<IConfiguration>().Object,
                NullLogger<AzureAppConfigurationWorker>.Instance));

            Assert.Contains("Azure App Configuration", ex.Message);
        }

        [Fact]
        public void Ctor_Throws_On_Null_Logger()
        {
            var config = new ConfigurationBuilder().Build();

            Assert.Throws<ArgumentNullException>(() => new AzureAppConfigurationWorker(
                Monitor(TimeSpan.FromSeconds(1)), config, null!));
        }

        [Fact]
        public void Ctor_Collects_Only_Refresher_Providers()
        {
            var refresher = new RefresherProvider();
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string> { { "A", "1" } })
                .Add(new Source(refresher))
                .Build();

            var worker = new AzureAppConfigurationWorker(Monitor(null), config, NullLogger<AzureAppConfigurationWorker>.Instance);

            Assert.Same(refresher, Assert.Single(worker.Refreshers));
        }

        [Fact]
        public async Task Execute_Refreshes_Until_Cancelled()
        {
            var refresher = new RefresherProvider();
            var config = new ConfigurationBuilder().Add(new Source(refresher)).Build();
            using var worker = new AzureAppConfigurationWorker(
                Monitor(TimeSpan.FromMilliseconds(20)), config, NullLogger<AzureAppConfigurationWorker>.Instance);

            await worker.StartAsync(CancellationToken.None);

            // Poll instead of a fixed delay: CI runners can be slow to schedule the timer loop.
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (refresher.Refreshes < 2 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20);
            }

            await worker.StopAsync(CancellationToken.None);

            Assert.True(refresher.Refreshes >= 2, $"refreshes: {refresher.Refreshes}");
        }

        [Fact]
        public async Task Execute_Does_Nothing_When_Interval_Is_Null()
        {
            var refresher = new RefresherProvider();
            var config = new ConfigurationBuilder().Add(new Source(refresher)).Build();
            using var worker = new AzureAppConfigurationWorker(
                Monitor(null), config, NullLogger<AzureAppConfigurationWorker>.Instance);

            await worker.StartAsync(CancellationToken.None);
            await worker.StopAsync(CancellationToken.None);

            Assert.Equal(0, refresher.Refreshes);
        }

        private static IOptionsMonitor<AzureAppConfigurationWorkerOptions> Monitor(TimeSpan? interval)
        {
            var mock = new Mock<IOptionsMonitor<AzureAppConfigurationWorkerOptions>>();
            mock.Setup(m => m.CurrentValue).Returns(new AzureAppConfigurationWorkerOptions { RefreshInterval = interval });
            return mock.Object;
        }

        private sealed class RefresherProvider : ConfigurationProvider, IConfigurationRefresher
        {
            private int _refreshes;

            public int Refreshes => Volatile.Read(ref _refreshes);

            public Uri AppConfigurationEndpoint => new Uri("https://x.azconfig.io");

            public Task RefreshAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public void ProcessPushNotification(PushNotification pushNotification, TimeSpan? maxDelay)
            {
            }

            public void SetDirty(TimeSpan? maxDelay)
            {
            }

            public Task<bool> TryRefreshAsync(CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref _refreshes);
                return Task.FromResult(true);
            }
        }

        private sealed class Source : IConfigurationSource
        {
            private readonly IConfigurationProvider _provider;

            public Source(IConfigurationProvider provider) => _provider = provider;

            public IConfigurationProvider Build(IConfigurationBuilder builder) => _provider;
        }
    }
}
