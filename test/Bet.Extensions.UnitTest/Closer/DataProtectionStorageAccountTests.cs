using System;
using System.Reflection;
using System.Threading.Tasks;

using Bet.Extensions.DataProtection.AzureStorage;

using Microsoft.Azure.Storage;
using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Bet.Extensions.UnitTest.Closer
{
    /// <summary>
    /// Exercises the private, offline account-resolution step of <see cref="KeyManagementOptionsSetup"/>
    /// (no storage calls are made).
    /// </summary>
    public class DataProtectionStorageAccountTests
    {
        [Fact]
        public async Task ConnectionString_Is_Used_When_Parseable()
        {
            var account = await GetAccount(new DataProtectionAzureStorageOptions
            {
                ConnectionString = "DefaultEndpointsProtocol=https;AccountName=myacct;AccountKey=bXlrZXk=;EndpointSuffix=core.windows.net",
            });

            Assert.Equal("myacct", account.Credentials.AccountName);
        }

        [Fact]
        public async Task Name_And_Token_Uses_Sas_Credentials()
        {
            var account = await GetAccount(new DataProtectionAzureStorageOptions
            {
                Name = "sasacct",
                Token = "?sv=2020-08-04&sig=abc",
            });

            Assert.True(account.Credentials.IsSAS);
            Assert.Contains("sasacct", account.BlobEndpoint.Host);
        }

        private static Task<CloudStorageAccount> GetAccount(DataProtectionAzureStorageOptions o)
        {
            var setup = new KeyManagementOptionsSetup(Microsoft.Extensions.Options.Options.Create(o), NullLogger<KeyManagementOptionsSetup>.Instance);
            var m = typeof(KeyManagementOptionsSetup).GetMethod("GetStorageAccountAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            return (Task<CloudStorageAccount>)m.Invoke(setup, new object?[] { o, default(System.Threading.CancellationToken) })!;
        }
    }
}
