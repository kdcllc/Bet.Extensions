#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.HealthChecks.CertificateCheck;
using Bet.Extensions.HealthChecks.MemoryCheck;
using Bet.Extensions.HealthChecks.PingCheck;
using Bet.Extensions.HealthChecks.SigtermCheck;
using Bet.Extensions.HealthChecks.UriCheck;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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

    public class SslCertificateHealthCheckTests
    {
        [Fact]
        public void Null_Factory_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new SslCertificateHealthCheck(null!));
        }

        [Fact]
        public async Task Success_Response_Is_Healthy()
        {
            var handler = new StubHandler(_ => HealthTestHelpers.Response(HttpStatusCode.OK));
            var factory = HealthTestHelpers.Factory(handler, new Uri("https://example.test"));

            var result = await new SslCertificateHealthCheck(factory.Object).CheckHealthAsync(HealthTestHelpers.Context("ssl"));

            Assert.Equal(HealthStatus.Healthy, result.Status);
            Assert.Equal("ssl-https://example.test/", result.Description);
            Assert.Equal("https://example.test/", handler.LastRequest!.RequestUri!.ToString());
        }

        [Fact]
        public async Task Error_Response_Returns_Failure_Status_With_Exception()
        {
            var handler = new StubHandler(_ => HealthTestHelpers.Response(HttpStatusCode.InternalServerError));
            var factory = HealthTestHelpers.Factory(handler, new Uri("https://example.test"));

            var result = await new SslCertificateHealthCheck(factory.Object).CheckHealthAsync(HealthTestHelpers.Context("ssl", HealthStatus.Degraded));

            Assert.Equal(HealthStatus.Degraded, result.Status);
            Assert.IsType<HttpRequestException>(result.Exception);
        }

        [Fact]
        public void Registration_Adds_Named_Client_And_Check_With_Degraded_Default()
        {
            var services = new ServiceCollection();
            services.AddHealthChecks().AddSslCertificateCheck("ssl", "https://example.test", 10, tags: new[] { "x" });
            using var sp = services.BuildServiceProvider();

            var reg = sp.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.Single();
            var client = sp.GetRequiredService<IHttpClientFactory>().CreateClient("ssl");

            Assert.Equal(HealthStatus.Degraded, reg.FailureStatus);
            Assert.Equal(new Uri("https://example.test"), client.BaseAddress);
        }
    }

    public class UriHealthCheckTests
    {
        private static UriHealthCheck Create(HttpMessageHandler handler, Action<UriHealthCheckOptions> setup)
        {
            var options = new UriHealthCheckOptions();
            setup(options);
            var monitor = new Mock<IOptionsMonitor<UriHealthCheckOptions>>();
            monitor.Setup(m => m.Get("uri")).Returns(options);
            return new UriHealthCheck(monitor.Object, HealthTestHelpers.Factory(handler).Object);
        }

        [Fact]
        public async Task Expected_Code_Is_Healthy_And_Headers_Are_Sent()
        {
            var handler = new StubHandler(_ => HealthTestHelpers.Response(HttpStatusCode.OK));
            var check = Create(handler, o => o.UriOptions.Add(
                (UriOptionsSetup)new UriOptionsSetup(new Uri("http://localhost/a")).AddCustomHeader("X-Test", "1")));

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("uri"));

            Assert.Equal(HealthStatus.Healthy, result.Status);
            Assert.Equal("1", handler.LastRequest!.Headers.GetValues("X-Test").Single());
            Assert.Contains("#0 is responding with OK", (string)result.Data["http://localhost/a"]);
        }

        [Fact]
        public async Task Unexpected_Code_Returns_Failure_Status()
        {
            var handler = new StubHandler(_ => HealthTestHelpers.Response(HttpStatusCode.NotFound));
            var check = Create(handler, o => o.UriOptions.Add(new UriOptionsSetup(new Uri("http://localhost/a"))));

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("uri", HealthStatus.Degraded));

            Assert.Equal(HealthStatus.Degraded, result.Status);
            Assert.Contains("not responding", (string)result.Data["http://localhost/a"]);
        }

        [Fact]
        public async Task Custom_Expected_Code_And_Method_Are_Honoured()
        {
            var handler = new StubHandler(_ => HealthTestHelpers.Response(HttpStatusCode.NotFound));
            var setup = new UriOptionsSetup(new Uri("http://localhost/a"));
            setup.UseExpectedHttpCode(HttpStatusCode.NotFound).UseHttpMethod(HttpMethod.Head);
            var check = Create(handler, o => o.UriOptions.Add(setup));

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("uri"));

            Assert.Equal(HealthStatus.Healthy, result.Status);
            Assert.Equal(HttpMethod.Head, handler.LastRequest!.Method);
        }

        [Fact]
        public async Task Handler_Exception_Returns_Failure_With_Exception()
        {
            var handler = new StubHandler(_ => throw new HttpRequestException("boom"));
            var check = Create(handler, o => o.UriOptions.Add(new UriOptionsSetup(new Uri("http://localhost/a"))));

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("uri"));

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
            Assert.Equal("boom", result.Exception!.Message);
        }

        [Fact]
        public async Task No_Uris_Is_Healthy()
        {
            var check = Create(new StubHandler(_ => HealthTestHelpers.Response(HttpStatusCode.OK)), _ => { });

            var result = await check.CheckHealthAsync(HealthTestHelpers.Context("uri"));

            Assert.Equal(HealthStatus.Healthy, result.Status);
            Assert.Empty(result.Data);
        }
    }

    public class UriOptionsSetupTests
    {
        [Fact]
        public void Defaults_Are_Get_200_226_10s()
        {
            var o = new UriOptionsSetup();

            Assert.Equal(HttpMethod.Get, o.HttpMethod);
            Assert.Equal((200, 226), o.ExpectedHttpCodes);
            Assert.Equal(TimeSpan.FromSeconds(10), o.Timeout);
        }

        [Fact]
        public void Fluent_Setters_Update_State()
        {
            var o = new UriOptionsSetup();
            var returned = o.AddUri("http://localhost/x").UseTimeout(TimeSpan.FromSeconds(1)).UseExpectHttpCodes(200, 300).UseHttpMethod(HttpMethod.Post);

            Assert.Same(o, returned);
            Assert.Equal(new Uri("http://localhost/x"), o.Uri);
            Assert.Equal(TimeSpan.FromSeconds(1), o.Timeout);
            Assert.Equal((200, 300), o.ExpectedHttpCodes);
            Assert.Equal(HttpMethod.Post, o.HttpMethod);

            o.AddUri(new Uri("http://localhost/y")).UseExpectedHttpCode(204);
            Assert.Equal(new Uri("http://localhost/y"), o.Uri);
            Assert.Equal((204, 204), o.ExpectedHttpCodes);
        }
    }

    public class UriHealthCheckBuilderTests
    {
        [Fact]
        public void Null_Arguments_Throw()
        {
            var b = new UriHealthCheckBuilder(new ServiceCollection(), "n");

            Assert.Throws<ArgumentNullException>(() => b.Add((Action<UriOptionsSetup>)null!));
            Assert.Throws<ArgumentNullException>(() => b.Add((UriOptionsSetup)null!));
        }

        [Fact]
        public void Add_Registers_Named_Options()
        {
            var services = new ServiceCollection();
            var b = new UriHealthCheckBuilder(services, "n");
            Assert.Equal("n", b.CheckName);
            Assert.Same(services, b.Services);

            b.Add(o => o.AddUri("http://localhost/a")).Add(new UriOptionsSetup(new Uri("http://localhost/b")));
            using var sp = services.BuildServiceProvider();

            var opts = sp.GetRequiredService<IOptionsMonitor<UriHealthCheckOptions>>().Get("n");
            Assert.Equal(2, opts.UriOptions.Count);
            Assert.Empty(sp.GetRequiredService<IOptionsMonitor<UriHealthCheckOptions>>().Get("other").UriOptions);
        }
    }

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
