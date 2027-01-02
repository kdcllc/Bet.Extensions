#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.HealthChecks.SigtermCheck;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    public class SigtermHealthCheckTests
    {
        [Fact]
        public async Task Healthy_When_Not_Stopping()
        {
            var lifetime = new Mock<IHostApplicationLifetime>();
            lifetime.SetupGet(l => l.ApplicationStopping).Returns(CancellationToken.None);

            var result = await new SigtermHealthCheck(lifetime.Object).CheckHealthAsync(HealthTestHelpers.Context("s"));

            Assert.Equal(HealthStatus.Healthy, result.Status);
        }

        [Fact]
        public async Task Failure_Status_When_Stopping_Requested()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var lifetime = new Mock<IHostApplicationLifetime>();
            lifetime.SetupGet(l => l.ApplicationStopping).Returns(cts.Token);

            var result = await new SigtermHealthCheck(lifetime.Object).CheckHealthAsync(HealthTestHelpers.Context("s", HealthStatus.Degraded));

            Assert.Equal(HealthStatus.Degraded, result.Status);
            Assert.Contains("ApplicationStopping", result.Description);
        }
    }
}
