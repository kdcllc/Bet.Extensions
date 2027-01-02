#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System;
using System.Net.Http;

using Bet.Extensions.HealthChecks.UriCheck;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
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
}
