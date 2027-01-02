using System;
using System.Reflection;

using Azure.Core;
using Azure.Storage.Blobs;

using Bet.Extensions.DataProtection.AzureStorage;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Bet.Extensions.UnitTest.Closer
{
    /// <summary>
    /// Exercises the private, offline blob-client resolution step of <see cref="KeyManagementOptionsSetup"/>
    /// (no storage calls are made).
    /// </summary>
    public class DataProtectionStorageAccountTests
    {
        [Fact]
        public void ConnectionString_Is_Used_When_Parseable()
        {
            var client = GetClient(new DataProtectionAzureStorageOptions
            {
                ConnectionString = "DefaultEndpointsProtocol=https;AccountName=myacct;AccountKey=bXlrZXk=;EndpointSuffix=core.windows.net",
                ContainerName = "cont",
                KeyBlobName = "keys.xml",
            });

            Assert.Equal("myacct", client.AccountName);
            Assert.Equal("cont", client.BlobContainerName);
            Assert.Equal("keys.xml", client.Name);
        }

        [Fact]
        public void Name_And_Token_Uses_Sas_Credentials()
        {
            var client = GetClient(new DataProtectionAzureStorageOptions
            {
                Name = "sasacct",
                Token = "?sv=2020-08-04&sig=abc",
                ContainerName = "cont",
                KeyBlobName = "keys.xml",
            });

            Assert.Equal("sasacct", client.AccountName);
            Assert.Equal("sasacct.blob.core.windows.net", client.Uri.Host);
            Assert.Equal("/cont/keys.xml", client.Uri.AbsolutePath);
        }

        [Fact]
        public void Name_Without_Token_Uses_Supplied_Credential()
        {
            var cred = new StubCredential();
            var opts = new DataProtectionAzureStorageOptions
            {
                Name = "msiacct",
                ContainerName = "cont",
                KeyBlobName = "keys.xml",
            };
            typeof(DataProtectionAzureStorageOptions)
                .GetProperty("Credential", BindingFlags.NonPublic | BindingFlags.Instance) !
                .SetValue(opts, cred);
            var client = GetClient(opts);

            Assert.Equal("msiacct", client.AccountName);
        }

        [Fact]
        public void No_Name_Or_ConnectionString_Throws()
        {
            var ex = Assert.Throws<TargetInvocationException>(() => GetClient(new DataProtectionAzureStorageOptions()));

            Assert.IsType<ArgumentException>(ex.InnerException);
        }

        [Fact]
        public async System.Threading.Tasks.Task Credential_Request_Carries_Bearer_Token()
        {
            var cred = new StubCredential();
            var handler = new StubHandler();
            var opts = new DataProtectionAzureStorageOptions { Name = "msiacct", ContainerName = "cont", KeyBlobName = "keys.xml" };
            typeof(DataProtectionAzureStorageOptions)
                .GetProperty("Credential", BindingFlags.NonPublic | BindingFlags.Instance) !
                .SetValue(opts, cred);
            var client = GetClient(opts, Options(handler));

            await client.ExistsAsync();

            Assert.True(cred.Calls > 0);
            var req = Assert.Single(handler.Requests);
            Assert.Equal("Bearer", req.Headers.Authorization?.Scheme);
            Assert.Equal("t", req.Headers.Authorization?.Parameter);
        }

        [Fact]
        public async System.Threading.Tasks.Task Sas_Request_Query_Has_Single_Question_Mark()
        {
            var handler = new StubHandler();
            var client = GetClient(
                new DataProtectionAzureStorageOptions { Name = "sasacct", Token = "?sv=2020-08-04&sig=abc", ContainerName = "cont", KeyBlobName = "keys.xml" },
                Options(handler));

            await client.ExistsAsync();

            var req = Assert.Single(handler.Requests);
            Assert.DoesNotContain("??", req.RequestUri!.ToString());
            Assert.Contains("sig=abc", req.RequestUri.Query);
            Assert.Null(req.Headers.Authorization);
        }

        [Fact]
        public void Exception_Message_Does_Not_Leak_ConnectionString()
        {
            var ex = Assert.Throws<TargetInvocationException>(() => GetClient(new DataProtectionAzureStorageOptions { ConnectionString = "secret-garbage" }));

            Assert.DoesNotContain("secret-garbage", ex.InnerException!.Message);
        }

        internal static BlobClientOptions Options(StubHandler handler)
        {
            var o = new BlobClientOptions { Transport = new Azure.Core.Pipeline.HttpClientTransport(new System.Net.Http.HttpClient(handler)) };
            o.Retry.MaxRetries = 0;
            return o;
        }

        private static BlobClient GetClient(DataProtectionAzureStorageOptions o, BlobClientOptions? co = null)
        {
            var setup = new KeyManagementOptionsSetup(Microsoft.Extensions.Options.Options.Create(o), NullLogger<KeyManagementOptionsSetup>.Instance);
            var m = typeof(KeyManagementOptionsSetup).GetMethod("CreateBlobClient", BindingFlags.NonPublic | BindingFlags.Instance) !;
            return (BlobClient)m.Invoke(setup, new object?[] { o, co }) !;
        }

        internal sealed class StubHandler : System.Net.Http.HttpMessageHandler
        {
            public System.Collections.Generic.List<System.Net.Http.HttpRequestMessage> Requests { get; } = new ();

            protected override System.Net.Http.HttpResponseMessage Send(System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken cancellationToken)
                => SendAsync(request, cancellationToken).GetAwaiter().GetResult();

            protected override System.Threading.Tasks.Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken cancellationToken)
            {
                Requests.Add(request);
                var code = request.Method == System.Net.Http.HttpMethod.Put ? System.Net.HttpStatusCode.Created : System.Net.HttpStatusCode.OK;
                return System.Threading.Tasks.Task.FromResult(new System.Net.Http.HttpResponseMessage(code));
            }
        }

        private sealed class StubCredential : TokenCredential
        {
            public int Calls { get; private set; }

            public override AccessToken GetToken(TokenRequestContext requestContext, System.Threading.CancellationToken cancellationToken)
            {
                Calls++;
                return new AccessToken("t", DateTimeOffset.UtcNow.AddHours(1));
            }

            public override System.Threading.Tasks.ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, System.Threading.CancellationToken cancellationToken)
                => new (GetToken(requestContext, cancellationToken));
        }
    }
}
