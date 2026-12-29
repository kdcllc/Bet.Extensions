using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

using Bet.Extensions.HealthChecks;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    public class HealthCheckResilienceTests
    {
        [Fact]
        public async Task Handler_Retries_On_500_Then_Succeeds()
        {
            var calls = 0;
            var inner = new StubHandler(_ => new HttpResponseMessage(calls++ < 2 ? HttpStatusCode.InternalServerError : HttpStatusCode.OK));
            using var client = new HttpClient(new HealthCheckResilienceHandler(2, TimeSpan.FromMilliseconds(1)) { InnerHandler = inner });

            var response = await client.GetAsync(new Uri("http://localhost/x"));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(3, inner.Calls);
        }

        [Fact]
        public async Task Handler_Does_Not_Retry_On_404()
        {
            var inner = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
            using var client = new HttpClient(new HealthCheckResilienceHandler(3, TimeSpan.FromMilliseconds(1)) { InnerHandler = inner });

            var response = await client.GetAsync(new Uri("http://localhost/x"));

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal(1, inner.Calls);
        }

        [Fact]
        public async Task Handler_Returns_Last_Response_When_Retries_Exhausted()
        {
            var inner = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            using var client = new HttpClient(new HealthCheckResilienceHandler(1, TimeSpan.FromMilliseconds(1)) { InnerHandler = inner });

            var response = await client.GetAsync(new Uri("http://localhost/x"));

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(2, inner.Calls);
        }

        [Theory]
        [InlineData(HttpStatusCode.RequestTimeout)]
        [InlineData((HttpStatusCode)429)]
        public async Task Handler_Retries_On_408_And_429(HttpStatusCode code)
        {
            var inner = new StubHandler(_ => new HttpResponseMessage(code));
            using var client = new HttpClient(new HealthCheckResilienceHandler(1, TimeSpan.FromMilliseconds(1)) { InnerHandler = inner });

            await client.GetAsync(new Uri("http://localhost/x"));

            Assert.Equal(2, inner.Calls);
        }

        [Fact]
        public void Handler_Rejects_Negative_Retry()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new HealthCheckResilienceHandler(-1));
        }

        [Fact]
        public void AddHealthCheckResilience_Null_Builder_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => HealthCheckHttpClientBuilderExtensions.AddHealthCheckResilience(null!));
        }

        [Fact]
        public async Task AddHealthCheckResilience_Retries_Through_Http_Resilience_On_Net10()
        {
            var inner = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
            var services = new ServiceCollection();
            services.AddHttpClient("hc")
                .ConfigurePrimaryHttpMessageHandler(() => inner)
                .AddHealthCheckResilience(retryCount: 2);
            using var sp = services.BuildServiceProvider();

            using var client = sp.GetRequiredService<IHttpClientFactory>().CreateClient("hc");
            var response = await client.GetAsync(new Uri("http://localhost/x"));

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.True(inner.Calls >= 2, "expected at least one retry");
        }
    }
}
