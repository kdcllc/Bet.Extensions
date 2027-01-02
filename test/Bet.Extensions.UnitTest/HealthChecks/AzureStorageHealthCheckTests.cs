#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;
using Bet.Extensions.HealthChecks.AzureStorage;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    public class AzureStorageHealthCheckTests
    {
        private static IOptionsMonitor<T> Monitor<T>(string name, T value)
            where T : class
        {
            var m = new Mock<IOptionsMonitor<T>>();
            m.Setup(x => x.Get(name)).Returns(value);
            return m.Object;
        }

        [Fact]
        public void Blob_Ctor_Null_Args_Throw()
        {
            var blob = Mock.Of<IStorageBlob<StorageBlobOptions>>();
            var mon = Mock.Of<IOptionsMonitor<StorageBlobOptions>>();
            var log = Mock.Of<ILogger<AzureBlobStorageHealthCheck>>();

            Assert.Throws<ArgumentNullException>(() => new AzureBlobStorageHealthCheck(null!, mon, log));
            Assert.Throws<ArgumentNullException>(() => new AzureBlobStorageHealthCheck(blob, null!, log));
            Assert.Throws<ArgumentNullException>(() => new AzureBlobStorageHealthCheck(blob, mon, null!));
        }

        [Fact]
        public async Task Blob_Null_Container_Returns_Failure_Status()
        {
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            blob.Setup(b => b.GetNamedContainer("b", It.IsAny<CancellationToken>()))
                .Returns(new Lazy<Task<BlobContainerClient>>(() => Task.FromResult<BlobContainerClient>(null!)));
            var check = new AzureBlobStorageHealthCheck(blob.Object, Monitor("b", new StorageBlobOptions { ContainerName = "c1" }), Mock.Of<ILogger<AzureBlobStorageHealthCheck>>());

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("b", HealthStatus.Degraded));

            Assert.Equal(HealthStatus.Degraded, result.Status);
            Assert.Contains("c1", result.Description);
        }

        [Fact]
        public async Task Blob_Storage_Exception_Returns_Failure_With_Exception()
        {
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            blob.Setup(b => b.GetNamedContainer("b", It.IsAny<CancellationToken>()))
                .Returns(new Lazy<Task<BlobContainerClient>>(() => Task.FromException<BlobContainerClient>(new InvalidOperationException("down"))));
            var check = new AzureBlobStorageHealthCheck(blob.Object, Monitor("b", new StorageBlobOptions()), Mock.Of<ILogger<AzureBlobStorageHealthCheck>>());

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("b"));

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
            Assert.Equal("down", result.Exception!.Message);
        }

        [Fact]
        public async Task Blob_Unreachable_Service_Returns_Failure_Without_Network()
        {
            // the container client is mocked: no request leaves the process.
            var container = new Mock<BlobContainerClient>();
            container.Setup(c => c.GetPropertiesAsync(null, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new RequestFailedException(503, "unavailable"));
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            blob.Setup(b => b.GetNamedContainer("b", It.IsAny<CancellationToken>()))
                .Returns(new Lazy<Task<BlobContainerClient>>(() => Task.FromResult(container.Object)));
            var check = new AzureBlobStorageHealthCheck(blob.Object, Monitor("b", new StorageBlobOptions()), Mock.Of<ILogger<AzureBlobStorageHealthCheck>>());
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("b"), cts.Token);

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
            Assert.NotNull(result.Exception);
        }

        [Fact]
        public void Queue_Ctor_Null_Args_Throw()
        {
            var q = Mock.Of<IStorageQueue<StorageQueueOptions>>();
            var mon = Mock.Of<IOptionsMonitor<StorageQueueOptions>>();
            var log = Mock.Of<ILogger<AzureQueueStorageHealthCheck>>();

            Assert.Throws<ArgumentNullException>(() => new AzureQueueStorageHealthCheck(null!, q, log));
            Assert.Throws<ArgumentNullException>(() => new AzureQueueStorageHealthCheck(mon, null!, log));
            Assert.Throws<ArgumentNullException>(() => new AzureQueueStorageHealthCheck(mon, q, null!));
        }

        [Fact]
        public async Task Queue_Null_Queue_Returns_Failure_Status()
        {
            var q = new Mock<IStorageQueue<StorageQueueOptions>>();
            q.Setup(b => b.GetNamedQueue("q", It.IsAny<CancellationToken>()))
                .Returns(new Lazy<Task<QueueClient>>(() => Task.FromResult<QueueClient>(null!)));
            var check = new AzureQueueStorageHealthCheck(Monitor("q", new StorageQueueOptions { QueueName = "q1" }), q.Object, Mock.Of<ILogger<AzureQueueStorageHealthCheck>>());

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("q", HealthStatus.Degraded));

            Assert.Equal(HealthStatus.Degraded, result.Status);
            Assert.Contains("q1", result.Description);
        }

        [Fact]
        public async Task Queue_Exception_Returns_Failure_With_Exception()
        {
            var q = new Mock<IStorageQueue<StorageQueueOptions>>();
            q.Setup(b => b.GetNamedQueue("q", It.IsAny<CancellationToken>()))
                .Returns(new Lazy<Task<QueueClient>>(() => Task.FromException<QueueClient>(new InvalidOperationException("qdown"))));
            var check = new AzureQueueStorageHealthCheck(Monitor("q", new StorageQueueOptions()), q.Object, Mock.Of<ILogger<AzureQueueStorageHealthCheck>>());

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("q"));

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
            Assert.Equal("qdown", result.Exception!.Message);
        }

        [Fact]
        public async Task Queue_Unreachable_Service_Returns_Failure_Without_Network()
        {
            var queue = new Mock<QueueClient>();
            queue.Setup(c => c.GetPropertiesAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new RequestFailedException(503, "unavailable"));
            var q = new Mock<IStorageQueue<StorageQueueOptions>>();
            q.Setup(b => b.GetNamedQueue("q", It.IsAny<CancellationToken>()))
                .Returns(new Lazy<Task<QueueClient>>(() => Task.FromResult(queue.Object)));
            var check = new AzureQueueStorageHealthCheck(Monitor("q", new StorageQueueOptions()), q.Object, Mock.Of<ILogger<AzureQueueStorageHealthCheck>>());
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("q"), cts.Token);

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
            Assert.NotNull(result.Exception);
        }

        [Fact]
        public void Builder_Extensions_Register_Checks_With_Degraded_Default()
        {
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
            var hc = services.AddHealthChecks();

            hc.AddAzureBlobStorageCheck("blob", "container", tags: new[] { "t" });
            hc.AddAzureQueuetorageCheck("queue", "q", TimeSpan.FromSeconds(5), failureStatus: HealthStatus.Unhealthy);
            using var sp = services.BuildServiceProvider();

            var regs = sp.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;
            Assert.Equal(HealthStatus.Degraded, regs.Single(r => r.Name == "blob").FailureStatus);
            Assert.Contains("t", regs.Single(r => r.Name == "blob").Tags);
            Assert.Equal(HealthStatus.Unhealthy, regs.Single(r => r.Name == "queue").FailureStatus);
        }
    }
}
