using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.Core;
using Azure.Security.KeyVault.Secrets;

using Microsoft.Extensions.Configuration;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureVault
{
    [Collection("AzureVaultSeam")]
    public class AzureVaultKeyBuilderTests
    {
        private const string Vault = "https://unit.vault.azure.net";

        [Fact]
        public void AddAzureKeyVault_With_Stub_Client_And_Prefix_Maps_Keys()
        {
            AzureVaultKeyBuilder.SecretClientFactory = Factory(Vault200);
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
                AzureVaultKeyBuilder.SecretClientFactory = null;
            }
        }

        [Fact]
        public void AddAzureKeyVault_Without_Prefix_Loads_All_Secrets_With_Reload_Interval()
        {
            AzureVaultKeyBuilder.SecretClientFactory = Factory(Vault200);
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
                AzureVaultKeyBuilder.SecretClientFactory = null;
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Unauthorized)]
        [InlineData(HttpStatusCode.InternalServerError)]
        public void AddAzureKeyVault_When_Vault_Fails_Returns_Configuration_Without_Vault_Sources(HttpStatusCode code)
        {
            AzureVaultKeyBuilder.SecretClientFactory = Factory(_ => throw new RequestFailedException((int)code, "denied"));
            try
            {
                var builder = Builder();
                var root = AzureVaultKeyBuilder.AddAzureKeyVault(builder, "Development", tokenAuthRetry: 1);

                Assert.Equal("1", root["A"]);
                Assert.DoesNotContain(builder.Sources, x => x.GetType().FullName!.Contains("AzureKeyVaultConfigurationSource"));
            }
            finally
            {
                AzureVaultKeyBuilder.SecretClientFactory = null;
            }
        }

        [Fact]
        public void AddAzureKeyVaults_With_Endpoints_Loads_Mapped_Keys_From_Each_Endpoint()
        {
            AzureVaultKeyBuilder.SecretClientFactory = Factory(Vault200);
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
                AzureVaultKeyBuilder.SecretClientFactory = null;
            }
        }

        [Fact]
        public void AddAzureKeyVault_When_Default_Credential_Unavailable_Falls_Back_To_Client_Secret()
        {
            var seen = new List<Type>();
            AzureVaultKeyBuilder.SecretClientFactory = (_, credential) =>
            {
                seen.Add(credential.GetType());
                return credential is Azure.Identity.ClientSecretCredential
                    ? new StubSecretClient(Vault200)
                    : throw new Azure.Identity.CredentialUnavailableException("no default credential");
            };
            try
            {
                var builder = Builder();
                builder.AddInMemoryCollection(new Dictionary<string, string>
                {
                    { "AzureVault:ClientId", "11111111-2222-3333-4444-555555555555" },
                    { "AzureVault:ClientSecret", "c2VjcmV0" },
                    { "AzureVault:TenantId", "11111111-2222-3333-4444-666666666666" },
                });

                var root = AzureVaultKeyBuilder.AddAzureKeyVault(builder, "Development", tokenAuthRetry: 0);

                Assert.Equal("val-dev--Key", root["Key"]);
                Assert.Equal("val-Shared", root["Shared"]);
                Assert.Equal(typeof(Azure.Identity.DefaultAzureCredential), seen[0]);
                Assert.Equal(typeof(Azure.Identity.ClientSecretCredential), seen[seen.Count - 1]);
            }
            finally
            {
                AzureVaultKeyBuilder.SecretClientFactory = null;
            }
        }

        [Fact]
        public void AddAzureKeyVault_With_Zero_Retries_Loads_Values()
        {
            AzureVaultKeyBuilder.SecretClientFactory = Factory(Vault200);
            try
            {
                var root = AzureVaultKeyBuilder.AddAzureKeyVault(Builder(), "Development", tokenAuthRetry: 0);

                Assert.Equal("val-dev--Key", root["Key"]);
                Assert.Equal("val-Shared", root["Shared"]);
            }
            finally
            {
                AzureVaultKeyBuilder.SecretClientFactory = null;
            }
        }

        [Fact]
        public void AddAzureKeyVault_Reloads_Changed_Secret_Values_After_Reload_Interval()
        {
            var version = 1;
            AzureVaultKeyBuilder.SecretClientFactory = Factory(n => $"v{Volatile.Read(ref version)}-{n}");
            try
            {
                var root = AzureVaultKeyBuilder.AddAzureKeyVault(
                    Builder(),
                    "Development",
                    reloadInterval: TimeSpan.FromMilliseconds(100));

                Assert.Equal("v1-Shared", root["Shared"]);

                Volatile.Write(ref version, 2);

                var deadline = DateTime.UtcNow.AddSeconds(10);
                while (root["Shared"] != "v2-Shared" && DateTime.UtcNow < deadline)
                {
                    Thread.Sleep(50);
                }

                Assert.Equal("v2-Shared", root["Shared"]);
            }
            finally
            {
                AzureVaultKeyBuilder.SecretClientFactory = null;
            }
        }

        [Fact]
        public void AddAzureKeyVault_Retries_When_Credential_Unavailable()
        {
            var attempts = 0;
            AzureVaultKeyBuilder.RetryDelay = _ => TimeSpan.Zero;
            AzureVaultKeyBuilder.SecretClientFactory = (_, _) =>
            {
                attempts++;
                throw new Azure.Identity.CredentialUnavailableException("no credential");
            };
            try
            {
                var root = AzureVaultKeyBuilder.AddAzureKeyVault(Builder(), "Development", tokenAuthRetry: 1);

                Assert.Equal(2, attempts);
                Assert.Equal("1", root["A"]);
            }
            finally
            {
                AzureVaultKeyBuilder.RetryDelay = a => TimeSpan.FromSeconds(Math.Pow(3, a + 1));
                AzureVaultKeyBuilder.SecretClientFactory = null;
            }
        }

        [Fact]
        public void CreateCredential_Selects_Credential_From_Options()
        {
            var secret = new Bet.Extensions.Options.AzureVaultOptions { ClientId = "id", ClientSecret = "c2VjcmV0", TenantId = "t" };
            var msi = new Bet.Extensions.Options.AzureVaultOptions { ClientId = "id" };
            var none = new Bet.Extensions.Options.AzureVaultOptions();

            Assert.IsType<Azure.Identity.ClientSecretCredential>(AzureVaultKeyBuilder.CreateCredential(secret, preferClientSecret: true));
            Assert.IsType<Azure.Identity.DefaultAzureCredential>(AzureVaultKeyBuilder.CreateCredential(secret, preferClientSecret: false));
            Assert.IsType<Azure.Identity.ManagedIdentityCredential>(AzureVaultKeyBuilder.CreateCredential(msi, preferClientSecret: false));
            Assert.IsType<Azure.Identity.DefaultAzureCredential>(AzureVaultKeyBuilder.CreateCredential(none, preferClientSecret: false));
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

        private static IConfigurationBuilder Builder(bool withBaseUrl = true)
        {
            var data = new Dictionary<string, string> { { "A", "1" } };
            if (withBaseUrl)
            {
                data["AzureVault:BaseUrl"] = Vault;
            }

            return new ConfigurationBuilder().AddInMemoryCollection(data);
        }

        private static Func<Uri, TokenCredential, SecretClient> Factory(Func<string, string> secrets)
            => (_, _) => new StubSecretClient(secrets);

        private static string Vault200(string name) => "val-" + name;

        private sealed class StubSecretClient : SecretClient
        {
            private static readonly string[] Names = { "dev--Key", "Shared", "prod--Other" };
            private readonly Func<string, string> _value;

            public StubSecretClient(Func<string, string> value)
                : base(new Uri(Vault), new StubCredential())
            {
                _value = value;
            }

            public override AsyncPageable<SecretProperties> GetPropertiesOfSecretsAsync(CancellationToken cancellationToken = default)
                => AsyncPageable<SecretProperties>.FromPages(new[] { ListPage() });

            public override Pageable<SecretProperties> GetPropertiesOfSecrets(CancellationToken cancellationToken = default)
                => Pageable<SecretProperties>.FromPages(new[] { ListPage() });

            public override Response<KeyVaultSecret> GetSecret(string name, string? version = null, CancellationToken cancellationToken = default)
                => Response.FromValue(Secret(name), null!);

            public override Task<Response<KeyVaultSecret>> GetSecretAsync(string name, string? version, SecretContentType? outContentType, CancellationToken cancellationToken)
                => Task.FromResult(Response.FromValue(Secret(name), null!));

            public override Task<Response<KeyVaultSecret>> GetSecretAsync(string name, string? version = null, CancellationToken cancellationToken = default)
            {
                return Task.FromResult(Response.FromValue(Secret(name), null!));
            }

            private Page<SecretProperties> ListPage()
                => Page<SecretProperties>.FromValues(Names.Select(n => Props(n)).ToList(), null, null!);

            private KeyVaultSecret Secret(string name) => SecretModelFactory.KeyVaultSecret(Props(name), _value(name));

            private SecretProperties Props(string name)
            {
                // the provider only reloads a secret whose UpdatedOn changed.
                var props = SecretModelFactory.SecretProperties(id: new Uri($"{Vault}/secrets/{name}/v1"), name: name, updatedOn: new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(_value("stamp").Sum(c => c)));
                props.Enabled = true;
                return props;
            }
        }

        private sealed class StubCredential : TokenCredential
        {
            public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
                => new AccessToken("t", DateTimeOffset.UtcNow.AddHours(1));

            public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
                => new ValueTask<AccessToken>(GetToken(requestContext, cancellationToken));
        }
    }
}
