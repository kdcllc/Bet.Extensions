#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

using Bet.Extensions.HealthChecks.UriCheck;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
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
}
