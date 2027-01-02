#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System.Threading.Tasks;

using Bet.Extensions.HealthChecks.MemoryCheck;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    public class MemoryHealthCheckTests
    {
        private static MemoryHealthCheck Create(long threshold)
        {
            var monitor = new Mock<IOptionsMonitor<MemoryCheckOptions>>();
            monitor.Setup(m => m.Get("mem")).Returns(new MemoryCheckOptions { Threshold = threshold });
            return new MemoryHealthCheck(monitor.Object);
        }

        [Fact]
        public async Task Below_Threshold_Is_Healthy_With_Gc_Data()
        {
            var result = await Create(long.MaxValue).CheckHealthAsync(HealthTestHelpers.Context("mem"));

            Assert.Equal(HealthStatus.Healthy, result.Status);
            Assert.True((long)result.Data["AllocatedBytes"] > 0);
            Assert.Contains("Gen0Collections", result.Data.Keys);
            Assert.Contains("Gen2Collections", result.Data.Keys);
        }

        [Fact]
        public async Task Above_Threshold_Returns_Registered_Failure_Status()
        {
            var result = await Create(1).CheckHealthAsync(HealthTestHelpers.Context("mem", HealthStatus.Degraded));

            Assert.Equal(HealthStatus.Degraded, result.Status);
            Assert.Contains(">= 1 bytes", result.Description);
        }

        [Fact]
        public void Default_Threshold_Is_One_Gigabyte()
        {
            Assert.Equal(1073741824L, new MemoryCheckOptions().Threshold);
        }
    }
}
