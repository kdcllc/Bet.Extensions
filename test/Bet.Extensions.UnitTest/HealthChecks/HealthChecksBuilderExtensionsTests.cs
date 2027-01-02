#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System;
using System.Linq;

using Bet.Extensions.HealthChecks.MemoryCheck;
using Bet.Extensions.HealthChecks.UriCheck;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    public class HealthChecksBuilderExtensionsTests
    {
        private static HealthCheckRegistration Single(ServiceCollection s)
        {
            using var sp = s.BuildServiceProvider();
            return sp.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.Single();
        }

        [Fact]
        public void AddSigtermCheck_Registers_Check()
        {
            var s = new ServiceCollection();
            s.AddHealthChecks().AddSigtermCheck("sig", HealthStatus.Degraded, new[] { "a" });

            var reg = Single(s);
            Assert.Equal("sig", reg.Name);
            Assert.Equal(HealthStatus.Degraded, reg.FailureStatus);
            Assert.Contains("a", reg.Tags);
        }

        [Fact]
        public void AddMemoryHealthCheck_Applies_Threshold_And_Default_Degraded()
        {
            var s = new ServiceCollection();
            s.AddHealthChecks().AddMemoryHealthCheck(thresholdInBytes: 42);
            using var sp = s.BuildServiceProvider();

            var reg = sp.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.Single();
            Assert.Equal("memory", reg.Name);
            Assert.Equal(HealthStatus.Degraded, reg.FailureStatus);
            Assert.Equal(42, sp.GetRequiredService<IOptionsMonitor<MemoryCheckOptions>>().Get("memory").Threshold);
        }

        [Fact]
        public void AddMemoryHealthCheck_Without_Threshold_Keeps_Default()
        {
            var s = new ServiceCollection();
            s.AddHealthChecks().AddMemoryHealthCheck("m");
            using var sp = s.BuildServiceProvider();

            Assert.Equal(1073741824L, sp.GetRequiredService<IOptionsMonitor<MemoryCheckOptions>>().Get("m").Threshold);
        }

        [Fact]
        public void AddUriHealthCheck_Both_Overloads_Register_Options()
        {
            var s = new ServiceCollection();
            var hc = s.AddHealthChecks();
            hc.AddUriHealthCheck("u1", (UriOptionsSetup o) => o.AddUri("http://localhost/1"), HealthStatus.Degraded);
            hc.AddUriHealthCheck("u2", (UriHealthCheckBuilder b) => b.Add(o => o.AddUri("http://localhost/2")));
            using var sp = s.BuildServiceProvider();

            var monitor = sp.GetRequiredService<IOptionsMonitor<UriHealthCheckOptions>>();
            Assert.Equal(new Uri("http://localhost/1"), monitor.Get("u1").UriOptions.Single().Uri);
            Assert.Equal(new Uri("http://localhost/2"), monitor.Get("u2").UriOptions.Single().Uri);
            var regs = sp.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;
            Assert.Equal(new[] { "u1", "u2" }, regs.Select(r => r.Name).ToArray());
            Assert.Equal(HealthStatus.Degraded, regs.First().FailureStatus);
        }

        [Fact]
        public void AddLoggerPublisher_And_SocketListener_Register_Publishers()
        {
            var s = new ServiceCollection();
            s.AddLogging();
            s.AddHealthChecks().AddLoggerPublisher().AddSocketListener(0);
            using var sp = s.BuildServiceProvider();

            var publishers = sp.GetServices<IHealthCheckPublisher>().Select(p => p.GetType().Name).ToList();
            Assert.Contains("LoggingHealthCheckPublisher", publishers);
            Assert.Contains("SocketHealthCheckPublisher", publishers);
        }
    }
}
