#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

using Bet.Extensions.HealthChecks.CertificateCheck;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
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
}
