#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    public class LoggingHealthCheckPublisherTests
    {
        private static HealthReport Report(HealthStatus overall, params (string, HealthStatus)[] entries)
        {
            var dict = entries.ToDictionary(
                e => e.Item1,
                e => new HealthReportEntry(e.Item2, null, TimeSpan.Zero, null, null));
            return new HealthReport(dict, TimeSpan.Zero);
        }

        private static int Critical(Mock<ILogger<Bet.Extensions.HealthChecks.Publishers.LoggingHealthCheckPublisher>> l) =>
            l.Invocations.Count(i => i.Method.Name == "Log" && (LogLevel)i.Arguments[0] == LogLevel.Critical);

        [Fact]
        public void Null_Args_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new Bet.Extensions.HealthChecks.Publishers.LoggingHealthCheckPublisher(new List<string>(), null!));
            Assert.Throws<ArgumentNullException>(() => new Bet.Extensions.HealthChecks.Publishers.LoggingHealthCheckPublisher(null!, Mock.Of<ILogger<Bet.Extensions.HealthChecks.Publishers.LoggingHealthCheckPublisher>>()));
        }

        [Fact]
        public async Task Logs_Critical_For_Unhealthy_Non_Excluded_Entries_Only()
        {
            var logger = new Mock<ILogger<Bet.Extensions.HealthChecks.Publishers.LoggingHealthCheckPublisher>>();
            var p = new Bet.Extensions.HealthChecks.Publishers.LoggingHealthCheckPublisher(new List<string> { "skip" }, logger.Object);

            await p.PublishAsync(Report(HealthStatus.Unhealthy, ("bad", HealthStatus.Unhealthy), ("skip", HealthStatus.Unhealthy), ("ok", HealthStatus.Healthy)), CancellationToken.None);

            Assert.Equal(1, Critical(logger));
        }

        [Fact]
        public async Task Healthy_Report_Logs_Nothing()
        {
            var logger = new Mock<ILogger<Bet.Extensions.HealthChecks.Publishers.LoggingHealthCheckPublisher>>();
            var p = new Bet.Extensions.HealthChecks.Publishers.LoggingHealthCheckPublisher(new List<string>(), logger.Object);

            await p.PublishAsync(Report(HealthStatus.Healthy, ("ok", HealthStatus.Healthy)), CancellationToken.None);

            Assert.Equal(0, Critical(logger));
        }

        [Fact]
        public async Task Cancelled_Token_Throws()
        {
            var p = new Bet.Extensions.HealthChecks.Publishers.LoggingHealthCheckPublisher(new List<string>(), Mock.Of<ILogger<Bet.Extensions.HealthChecks.Publishers.LoggingHealthCheckPublisher>>());
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAsync<OperationCanceledException>(() => p.PublishAsync(Report(HealthStatus.Healthy), cts.Token));
        }
    }
}
