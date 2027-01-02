using System;
using System.Net;
using System.Net.Http;

using Microsoft.Extensions.Diagnostics.HealthChecks;

using Moq;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    internal static class HealthTestHelpers
    {
        public static HealthCheckContext Context(string name, HealthStatus failure = HealthStatus.Unhealthy)
        {
            return new HealthCheckContext
            {
                Registration = new HealthCheckRegistration(name, Mock.Of<IHealthCheck>(), failure, null)
            };
        }

        public static Mock<IHttpClientFactory> Factory(HttpMessageHandler handler, Uri? baseAddress = null)
        {
            var factory = new Mock<IHttpClientFactory>();
            factory.Setup(f => f.CreateClient(It.IsAny<string>()))
                .Returns(() => new HttpClient(handler, false) { BaseAddress = baseAddress });
            return factory;
        }

        public static HttpResponseMessage Response(HttpStatusCode code) => new HttpResponseMessage(code);
    }
}
