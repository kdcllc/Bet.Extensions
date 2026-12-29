using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

using Moq;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    internal sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public int Calls { get; private set; }

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastRequest = request;
            return Task.FromResult(_responder(request));
        }
    }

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
