using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Azure.KeyVault;
using Microsoft.Extensions.Configuration;
using Microsoft.Rest;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureVault
{
    [Collection("AzureVaultSeam")]
    public class AzureVaultKeyBuilderTests
    {
        [Fact]
        public void AddAzureKeyVault_With_Stub_Client_And_Prefix_Maps_Keys()
        {
            AzureVaultKeyBuilder.KeyVaultClientFactory = Factory(Vault200);
            try
            {
                var root = AzureVaultKeyBuilder.AddAzureKeyVault(Builder(), "Development", tokenAuthRetry: 1);

                Assert.Equal("1", root["A"]);
                Assert.Equal("val-dev--Key", root["Key"]);
                Assert.Equal("val-Shared", root["Shared"]);
                Assert.Null(root["Other"]);
            }
            finally
            {
                AzureVaultKeyBuilder.KeyVaultClientFactory = null;
            }
        }

        [Fact]
        public void AddAzureKeyVault_Without_Prefix_Loads_All_Secrets_With_Reload_Interval()
        {
            AzureVaultKeyBuilder.KeyVaultClientFactory = Factory(Vault200);
            try
            {
                var root = AzureVaultKeyBuilder.AddAzureKeyVault(
                    Builder(),
                    "Development",
                    usePrefix: false,
                    reloadInterval: TimeSpan.FromHours(1));

                Assert.Equal("val-dev--Key", root["dev:Key"]);
                Assert.Equal("val-prod--Other", root["prod:Other"]);
            }
            finally
            {
                AzureVaultKeyBuilder.KeyVaultClientFactory = null;
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Unauthorized)]
        [InlineData(HttpStatusCode.InternalServerError)]
        public void AddAzureKeyVault_When_Vault_Fails_Returns_Configuration_Without_Vault_Sources(HttpStatusCode code)
        {
            AzureVaultKeyBuilder.KeyVaultClientFactory = Factory(_ => new HttpResponseMessage(code));
            try
            {
                var builder = Builder();
                var root = AzureVaultKeyBuilder.AddAzureKeyVault(builder, "Development", tokenAuthRetry: 1);

                Assert.Equal("1", root["A"]);
                Assert.DoesNotContain(builder.Sources, x => x.GetType().FullName!.Contains("AzureKeyVaultConfigurationSource"));
            }
            finally
            {
                AzureVaultKeyBuilder.KeyVaultClientFactory = null;
            }
        }

        [Fact]
        public void AddAzureKeyVaults_With_Endpoints_Loads_Mapped_Keys_From_Each_Endpoint()
        {
            AzureVaultKeyBuilder.KeyVaultClientFactory = Factory(Vault200);
            try
            {
                var builder = Builder(false);
                var root = AzureVaultKeyBuilder.AddAzureKeyVaults(builder, Vault + ";" + Vault, hostingEnviromentName: "Development");

                Assert.Equal("1", root["A"]);
                Assert.Equal("val-Shared", root["Shared"]);
                Assert.Equal("val-dev--Key", root["Key"]);
                Assert.Null(root["Other"]);
                Assert.Equal(1 + 2 + 2, builder.Sources.Count);
            }
            finally
            {
                AzureVaultKeyBuilder.KeyVaultClientFactory = null;
            }
        }

        private const string Vault = "https://unit.vault.azure.net";

        private static IConfigurationBuilder Builder(bool withBaseUrl = true)
        {
            var data = new Dictionary<string, string> { { "A", "1" } };
            if (withBaseUrl)
            {
                data["AzureVault:BaseUrl"] = Vault;
            }

            return new ConfigurationBuilder().AddInMemoryCollection(data);
        }

        private static Func<KeyVaultClient> Factory(Func<HttpRequestMessage, HttpResponseMessage> respond)
            => () => new KeyVaultClient(new TokenCredentials("t"), new StubHandler(respond));

        private static HttpResponseMessage Json(string body)
            => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        private static HttpResponseMessage Vault200(HttpRequestMessage r)
        {
            var path = r.RequestUri!.AbsolutePath;
            if (path.TrimEnd('/') == "/secrets")
            {
                return Json("{\"value\":[" +
                    "{\"id\":\"" + Vault + "/secrets/dev--Key/v1\",\"attributes\":{\"enabled\":true}}," +
                    "{\"id\":\"" + Vault + "/secrets/Shared/v1\",\"attributes\":{\"enabled\":true}}," +
                    "{\"id\":\"" + Vault + "/secrets/prod--Other/v1\",\"attributes\":{\"enabled\":true}}]}");
            }

            var name = path.Split('/')[2];
            return Json("{\"value\":\"val-" + name + "\",\"attributes\":{\"enabled\":true},\"id\":\"" + Vault + "/secrets/" + name + "/v1\"}");
        }

        private sealed class StubHandler : DelegatingHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                { var response = _respond(request); response.RequestMessage = request; return Task.FromResult(response); }
        }

        [Fact]
        public void AddAzureKeyVault_Without_Any_Section_Does_Not_Throw()
        {
            var builder = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string> { { "A", "1" } });

            var root = AzureVaultKeyBuilder.AddAzureKeyVault(builder, "Development");

            Assert.Equal("1", root["A"]);
        }

        [Fact]
        public void AddAzureKeyVaults_With_Empty_Endpoints_Adds_No_Sources()
        {
            var builder = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string> { { "A", "1" } });

            var root = AzureVaultKeyBuilder.AddAzureKeyVaults(builder, string.Empty, hostingEnviromentName: "Development");

            Assert.Equal("1", root["A"]);
            Assert.Single(builder.Sources);
            Assert.Single(root.Providers);
        }
    }
}
