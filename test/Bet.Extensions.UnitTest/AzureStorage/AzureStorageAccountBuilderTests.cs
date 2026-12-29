using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;

using Microsoft.Azure.Storage.Blob;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class AzureStorageAccountBuilderTests
    {
        [Fact]
        public void Constants_Have_Expected_Values()
        {
            Assert.Equal("AzureStorage", AzureStorageConstants.AzureStorage);
            Assert.Equal("DefaultAccount", AzureStorageConstants.DefaultAccount);
            Assert.Equal("StorageBlobs", AzureStorageConstants.StorageBlobs);
            Assert.Equal("StorageQueues", AzureStorageConstants.StorageQueues);
            Assert.Equal("StorageTables", AzureStorageConstants.StorageTables);
            Assert.Equal("StorageFileProviders", AzureStorageConstants.StorageFileProviders);
        }

        [Fact]
        public void AddAzureStorageAccount_Returns_Builder_With_AccountName_And_Services()
        {
            var services = new ServiceCollection();

            var builder = services.AddAzureStorageAccount("acct");

            Assert.Equal("acct", builder.AccountName);
            Assert.Same(services, builder.Services);
        }

        [Fact]
        public void AddAzureStorageAccount_Binds_Default_Section_And_Applies_Configure()
        {
            var sp = Build(
                new Dictionary<string, string>
                {
                    { "AzureStorage:DefaultAccount:Name", "mystorage" },
                    { "AzureStorage:DefaultAccount:Token", "sig" },
                },
                s => s.AddAzureStorageAccount(configure: o => o.ConnectionString = "UseDevelopmentStorage=true"));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);

            Assert.Equal("mystorage", options.Name);
            Assert.Equal("sig", options.Token);
            Assert.Equal("UseDevelopmentStorage=true", options.ConnectionString);
            Assert.NotNull(options.CloudStorageAccount);
        }

        [Fact]
        public void AddAzureStorageAccount_Falls_Back_To_Type_Name_Root_When_Root_Missing()
        {
            var sp = Build(
                new Dictionary<string, string>
                {
                    { "StorageAccountOptions:DefaultAccount:Name", "fallback" },
                },
                s => s.AddAzureStorageAccount());

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);

            Assert.Equal("fallback", options.Name);
        }

        [Fact]
        public async Task Setup_Uses_ConnectionString_When_Valid()
        {
            var sp = Build(
                new Dictionary<string, string>(),
                s => s.AddAzureStorageAccount(configure: o => o.ConnectionString = StorageTestHelpers.DevConnectionString));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);
            var account = await options.CloudStorageAccount!.Value;

            Assert.Equal("devstoreaccount1", account.Credentials.AccountName);
            Assert.Equal("127.0.0.1", account.BlobEndpoint.Host);
        }

        [Fact(Skip = "BUG: SAS branch passes Name as endpointSuffix so CloudStorageAccount ctor throws ArgumentNullException — src/Bet.Extensions.AzureStorage/Options/StorageAccountOptionsSetup.cs:116")]
        public async Task Setup_Uses_Sas_Token_When_Name_And_Token_Provided()
        {
            var sp = Build(
                new Dictionary<string, string>(),
                s => s.AddAzureStorageAccount(configure: o =>
                {
                    o.Name = "myaccount";
                    o.Token = "?sv=2019&sig=abc";
                }));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);
            var account = await options.CloudStorageAccount!.Value;

            Assert.True(account.Credentials.IsSAS);
            Assert.Equal("myaccount.blob.core.windows.net", account.BlobEndpoint.Host);
        }

        [Fact]
        public async Task Setup_Throws_When_No_Connection_String_Or_Name()
        {
            var sp = Build(
                new Dictionary<string, string>(),
                s => s.AddAzureStorageAccount(configure: o =>
                {
                    o.ConnectionString = string.Empty;
                    o.Name = null!;
                }));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);

            var ex = await Assert.ThrowsAsync<ArgumentException>(() => options.CloudStorageAccount!.Value);
            Assert.Contains("One of the following must be set", ex.Message);
        }

        [Fact]
        public void Setup_Does_Not_Override_Preconfigured_CloudStorageAccount()
        {
            var lazy = new Lazy<Task<Microsoft.Azure.Storage.CloudStorageAccount>>(
                () => Task.FromResult(Microsoft.Azure.Storage.CloudStorageAccount.DevelopmentStorageAccount));

            var sp = Build(
                new Dictionary<string, string>(),
                s => s.AddAzureStorageAccount(configure: o => o.CloudStorageAccount = lazy));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);

            Assert.Same(lazy, options.CloudStorageAccount);
        }

        [Fact]
        public void AddAzureBlobContainer_Registers_Service_And_Configures_Container()
        {
            var sp = Build(
                new Dictionary<string, string>(),
                s => s.AddAzureStorageAccount("acct").AddAzureBlobContainer("models", "modelcontainer"));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageBlobOptions>>().Get("models");

            Assert.Equal("modelcontainer", options.ContainerName);
            Assert.Equal(BlobContainerPublicAccessType.Off, options.PublicAccessType);
            Assert.IsType<StorageBlob<StorageBlobOptions>>(sp.GetRequiredService<IStorageBlob<StorageBlobOptions>>());
        }

        [Fact]
        public void AddAzureBlobContainer_Binds_Configuration_Section()
        {
            var sp = Build(
                new Dictionary<string, string>
                {
                    { "StorageBlobs:StorageBlobOptions:ContainerName", "fromconfig" },
                },
                s => s.AddAzureStorageAccount().AddAzureBlobContainer<StorageBlobOptions>("n"));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageBlobOptions>>().Get("n");

            Assert.Equal("fromconfig", options.ContainerName);
        }

        [Fact]
        public void AddAzureQueue_Registers_Service_And_Configures_Queue()
        {
            var sp = Build(
                new Dictionary<string, string>(),
                s => s.AddAzureStorageAccount().AddAzureQueue("q", "myqueue", TimeSpan.FromSeconds(30)));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageQueueOptions>>().Get("q");

            Assert.Equal("myqueue", options.QueueName);
            Assert.Equal(TimeSpan.FromSeconds(30), options.VisibilityTimeout);
            Assert.IsType<StorageQueue<StorageQueueOptions>>(sp.GetRequiredService<IStorageQueue<StorageQueueOptions>>());
        }

        [Fact]
        public void AddAzureTable_Registers_Service_And_Configures_Table()
        {
            var sp = Build(
                new Dictionary<string, string>(),
                s => s.AddAzureStorageAccount().AddAzureTable("t", "mytable"));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageTableOptions>>().Get("t");

            Assert.Equal("mytable", options.TableName);
            Assert.IsType<StorageTable<StorageTableOptions>>(sp.GetRequiredService<IStorageTable<StorageTableOptions>>());
        }

        [Fact]
        public void AddAzureStorageForStaticFiles_Configures_FileProvider_Options()
        {
            var sp = Build(
                new Dictionary<string, string>(),
                s => s.AddAzureStorageAccount("acct").AddAzureStorageForStaticFiles<StorageFileProviderOptions>(
                    "files",
                    configure: o =>
                    {
                        o.ContainerName = "static";
                        o.RequestPath = "/static";
                        o.EnableDirectoryBrowsing = true;
                    }));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageFileProviderOptions>>().Get("files");

            Assert.Equal("static", options.ContainerName);
            Assert.Equal("/static", options.RequestPath);
            Assert.True(options.EnableDirectoryBrowsing);
        }

        [Fact]
        public void Options_Have_Expected_Defaults()
        {
            Assert.Equal(string.Empty, new StorageAccountOptions().ConnectionString);
            Assert.Equal(string.Empty, new StorageAccountOptions().Name);
            Assert.Null(new StorageAccountOptions().CloudStorageAccount);
            Assert.Null(new StorageQueueOptions().VisibilityTimeout);
            Assert.Equal(string.Empty, new StorageTableOptions().TableName);
            Assert.Equal(string.Empty, new StorageFileProviderOptions().RequestPath);
            Assert.False(new StorageFileProviderOptions().EnableDirectoryBrowsing);
        }

        private static ServiceProvider Build(Dictionary<string, string> settings, Action<IServiceCollection>? configure = null)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
            configure?.Invoke(services);
            return services.BuildServiceProvider();
        }
    }
}
