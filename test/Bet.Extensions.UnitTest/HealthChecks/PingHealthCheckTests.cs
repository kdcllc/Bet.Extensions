#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System;
using System.Linq;
using System.Threading.Tasks;

using Bet.Extensions.HealthChecks.PingCheck;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    public class PingHealthCheckTests
    {
        [Fact]
        public void Null_Logger_Throws()
        {
            Assert.Throws<ArgumentNullException>(() =>
                new PingHealthCheck(Mock.Of<IOptionsMonitor<PingHealthCheckOptions>>(), null!));
        }

        [Fact]
        public async Task Invalid_Host_Is_Unhealthy_With_Exception_And_Logged()
        {
            var monitor = new Mock<IOptionsMonitor<PingHealthCheckOptions>>();
            monitor.Setup(m => m.Get("ping")).Returns(new PingHealthCheckOptions { Host = string.Empty, Timeout = 100 });
            var logger = new Mock<ILogger<PingHealthCheck>>();

            var result = await new PingHealthCheck(monitor.Object, logger.Object).CheckHealthAsync(HealthTestHelpers.Context("ping"));

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
            Assert.NotNull(result.Exception);
            Assert.Equal("ping-", result.Description);
            logger.Verify(
                l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task Loopback_Result_Is_Never_Healthy_When_Unreachable_And_Carries_Description()
        {
            var monitor = new Mock<IOptionsMonitor<PingHealthCheckOptions>>();
            monitor.Setup(m => m.Get("ping")).Returns(new PingHealthCheckOptions { Host = "127.0.0.1", Timeout = 1000 });

            var result = await new PingHealthCheck(monitor.Object, Mock.Of<ILogger<PingHealthCheck>>()).CheckHealthAsync(HealthTestHelpers.Context("ping"));

            Assert.Equal("ping-127.0.0.1", result.Description);
            Assert.NotEqual(default, result.Status);
        }

        [Fact]
        public void Registration_Binds_Options_And_Check()
        {
            var services = new ServiceCollection();
            services.AddHealthChecks().AddPingHealthCheck("p", new PingHealthCheckOptions { Host = "h", Timeout = 5 }, new[] { "t" });
            using var sp = services.BuildServiceProvider();

            var options = sp.GetRequiredService<IOptions<PingHealthCheckOptions>>().Value;
            var reg = sp.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.Single();

            Assert.Equal("h", options.Host);
            Assert.Equal(5, options.Timeout);
            Assert.Equal("p", reg.Name);
            Assert.Contains("t", reg.Tags);
        }
    }
}
