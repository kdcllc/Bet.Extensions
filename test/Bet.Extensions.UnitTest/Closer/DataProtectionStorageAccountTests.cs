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
                .GetProperty("Credential", BindingFlags.NonPublic | BindingFlags.Instance)!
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

        private static BlobClient GetClient(DataProtectionAzureStorageOptions o)
        {
            var setup = new KeyManagementOptionsSetup(Microsoft.Extensions.Options.Options.Create(o), NullLogger<KeyManagementOptionsSetup>.Instance);
            var m = typeof(KeyManagementOptionsSetup).GetMethod("CreateBlobClient", BindingFlags.NonPublic | BindingFlags.Instance)!;
            return (BlobClient)m.Invoke(setup, new object?[] { o })!;
        }

        private sealed class StubCredential : TokenCredential
        {
            public override AccessToken GetToken(TokenRequestContext requestContext, System.Threading.CancellationToken cancellationToken)
                => new AccessToken("t", DateTimeOffset.UtcNow.AddHours(1));

            public override System.Threading.Tasks.ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, System.Threading.CancellationToken cancellationToken)
                => new(GetToken(requestContext, cancellationToken));
        }
    }
}
