using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Identity;
using Azure.Storage.Blobs.Models;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Moq;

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
                new Dictionary<string, string?>
                {
                    { "AzureStorage:DefaultAccount:Name", "mystorage" },
                    { "AzureStorage:DefaultAccount:Token", "sig" },
                },
                s => s.AddAzureStorageAccount(configure: o => o.ConnectionString = "UseDevelopmentStorage=true"));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);

            Assert.Equal("mystorage", options.Name);
            Assert.Equal("sig", options.Token);
            Assert.Equal("UseDevelopmentStorage=true", options.ConnectionString);
            Assert.NotNull(options.Account);
        }

        [Fact]
        public void AddAzureStorageAccount_Falls_Back_To_Type_Name_Root_When_Root_Missing()
        {
            var sp = Build(
                new Dictionary<string, string?>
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
                new Dictionary<string, string?>(),
                s => s.AddAzureStorageAccount(configure: o => o.ConnectionString = StorageTestHelpers.DevConnectionString));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);
            var account = await options.Account!.Value;

            Assert.Equal("devstoreaccount1", account.BlobService.AccountName);
            Assert.Equal("devstoreaccount1", account.QueueService.AccountName);
            Assert.Equal("devstoreaccount1", account.TableService.AccountName);
            Assert.Equal("127.0.0.1", account.BlobService.Uri.Host);
        }

        [Fact]
        public async Task Setup_Uses_Sas_Token_When_Name_And_Token_Provided()
        {
            var sp = Build(
                new Dictionary<string, string?>(),
                s => s.AddAzureStorageAccount(configure: o =>
                {
                    o.Name = "myaccount";
                    o.Token = "?sv=2019&sig=abc";
                }));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);
            var account = await options.Account!.Value;

            Assert.Equal("myaccount.blob.core.windows.net", account.BlobService.Uri.Host);
            Assert.Equal("myaccount.queue.core.windows.net", account.QueueService.Uri.Host);
            Assert.Equal("myaccount.table.core.windows.net", account.TableService.Uri.Host);
        }

        [Fact]
        public async Task Sas_Token_Is_Sent_As_Query_Signature_Without_Bearer_Header()
        {
            var handler = new RecordingHandler();

            var request = await FirstRequestAsync(handler, o =>
            {
                o.Name = "myaccount";
                o.Token = "?sv=2019&sig=abc";
            });

            Assert.Contains("sig=abc", request.Query);
            Assert.Equal("myaccount.blob.core.windows.net", request.Host);
            Assert.Null(request.Authorization);
        }

        [Fact]
        public async Task Explicit_Credential_Is_Sent_As_Bearer_Token()
        {
            var handler = new RecordingHandler();

            var request = await FirstRequestAsync(handler, o =>
            {
                o.Name = "myaccount";
                o.Credential = Credential("explicit-token");
            });

            Assert.Equal("Bearer explicit-token", request.Authorization);
            Assert.DoesNotContain("sig=", request.Query);
        }

        [Fact]
        public async Task Credential_Registered_In_DI_Is_Sent_As_Bearer_Token()
        {
            var handler = new RecordingHandler();

            var request = await FirstRequestAsync(
                handler,
                o => o.Name = "myaccount",
                services => services.AddSingleton(Credential("di-token")));

            Assert.Equal("Bearer di-token", request.Authorization);
        }

        [Fact]
        public async Task Sas_Uri_Keeps_Its_Own_Endpoint_And_Derives_Queue_And_Table()
        {
            var handler = new RecordingHandler();
            var sp = Build(
                new Dictionary<string, string?>(),
                s => s.AddAzureStorageAccount(configure: o =>
                {
                    o.Token = "https://sasaccount.blob.sovereign.test/?sv=1&sig=z";
                    o.Transport = new HttpClientTransport(new HttpClient(handler));
                }));
            var account = await sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty).Account!.Value;

            await CallAsync(() => account.BlobService.GetPropertiesAsync());
            await CallAsync(() => account.QueueService.GetPropertiesAsync());
            await CallAsync(() => account.TableService.GetPropertiesAsync());

            Assert.Equal(
                new[] { "sasaccount.blob.sovereign.test", "sasaccount.queue.sovereign.test", "sasaccount.table.sovereign.test" },
                handler.Requests.Select(r => r.Host).ToArray());
            Assert.All(handler.Requests, r => Assert.Contains("sig=z", r.Query));
        }

        [Fact]
        public async Task Container_Scoped_Sas_Uri_Yields_Account_Endpoint_And_Container()
        {
            const string sasUri = "https://acct.blob.core.windows.net/certs?sv=2019&sig=abc";

            var (sas, endpoint, container) = StorageAccountOptionsSetup.ParseSas(sasUri);
            Assert.Equal("sv=2019&sig=abc", sas);
            Assert.Equal("https://acct.blob.core.windows.net/", endpoint!.AbsoluteUri);
            Assert.Equal("certs", container);

            var sp = Build(new Dictionary<string, string?>(), s => s.AddAzureStorageAccount(configure: o => o.Token = sasUri));
            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);
            var account = await options.Account!.Value;

            Assert.Equal("certs", options.SasContainerName);
            Assert.Equal("https://acct.blob.core.windows.net/", account.BlobService.Uri.AbsoluteUri);
        }

        [Theory]
        [InlineData("http://127.0.0.1:10000/devstoreaccount1?sv=1&sig=x", "http://127.0.0.1:10000/devstoreaccount1", null)]
        [InlineData("http://azurite:10000/devstoreaccount1?sv=1&sig=x", "http://azurite:10000/devstoreaccount1", null)]
        [InlineData("http://127.0.0.1:10000/devstoreaccount1/certs?sv=1&sig=x", "http://127.0.0.1:10000/devstoreaccount1", "certs")]
        public void Azurite_Path_Style_Sas_Uri_Keeps_Account_Segment(string sasUri, string endpoint, string? container)
        {
            var parsed = StorageAccountOptionsSetup.ParseSas(sasUri);

            Assert.Equal(endpoint, parsed.Endpoint!.AbsoluteUri.TrimEnd('/'));
            Assert.Equal(container, parsed.Container);
        }

        [Fact]
        public async Task Setup_Accepts_Sas_Uri_And_Derives_Account_Name()
        {
            var sp = Build(
                new Dictionary<string, string?>(),
                s => s.AddAzureStorageAccount(configure: o => o.Token = "https://sasaccount.blob.core.windows.net/?sv=2019&sig=abc"));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);
            var account = await options.Account!.Value;

            Assert.Equal("sasaccount.blob.core.windows.net", account.BlobService.Uri.Host);
            Assert.Equal("sasaccount.queue.core.windows.net", account.QueueService.Uri.Host);
        }

        [Fact]
        public async Task Setup_Uses_Token_Credential_Endpoints_When_Only_Name_Provided()
        {
            var sp = Build(
                new Dictionary<string, string?>(),
                s => s.AddAzureStorageAccount(configure: o => o.Name = "msiaccount"));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);
            var account = await options.Account!.Value;

            Assert.Equal("msiaccount.blob.core.windows.net", account.BlobService.Uri.Host);
            Assert.Equal("msiaccount.table.core.windows.net", account.TableService.Uri.Host);
        }

        [Fact]
        public void ResolveCredential_Prefers_Explicit_Credential()
        {
            var explicitCredential = new Mock<TokenCredential>().Object;
            var setup = new StorageAccountOptionsSetup(NullLogger<StorageAccountOptionsSetup>.Instance, new Mock<TokenCredential>().Object);

            var result = setup.ResolveCredential(new StorageAccountOptions { Name = "a", ClientId = "id", Credential = explicitCredential });

            Assert.Same(explicitCredential, result);
        }

        [Fact]
        public void ResolveCredential_Uses_Managed_Identity_When_ClientId_Set()
        {
            var setup = new StorageAccountOptionsSetup(NullLogger<StorageAccountOptionsSetup>.Instance, new Mock<TokenCredential>().Object);

            var result = setup.ResolveCredential(new StorageAccountOptions { Name = "a", ClientId = "00000000-0000-0000-0000-000000000001" });

            Assert.IsType<ManagedIdentityCredential>(result);
        }

        [Fact]
        public void ResolveCredential_Uses_Credential_Registered_In_DI()
        {
            var registered = new Mock<TokenCredential>().Object;
            var sp = Build(
                new Dictionary<string, string?>(),
                s =>
                {
                    s.AddSingleton(registered);
                    s.AddAzureStorageAccount(configure: o => o.Name = "diaccount");
                });

            var setup = sp.GetServices<IPostConfigureOptions<StorageAccountOptions>>().OfType<StorageAccountOptionsSetup>().First();

            Assert.Same(registered, setup.ResolveCredential(new StorageAccountOptions { Name = "diaccount" }));
        }

        [Fact]
        public void ResolveCredential_Falls_Back_To_DefaultAzureCredential()
        {
            var setup = new StorageAccountOptionsSetup(NullLogger<StorageAccountOptionsSetup>.Instance);

            Assert.IsType<DefaultAzureCredential>(setup.ResolveCredential(new StorageAccountOptions { Name = "a" }));
        }

        [Fact]
        public void Setup_Throws_When_No_Connection_String_Or_Name()
        {
            var sp = Build(
                new Dictionary<string, string?>(),
                s => s.AddAzureStorageAccount(configure: o =>
                {
                    o.ConnectionString = string.Empty;
                    o.Name = string.Empty;
                }));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);

            var ex = Assert.Throws<ArgumentException>(() => options.Account!.Value.GetAwaiter().GetResult());
            Assert.Contains("One of the following must be set", ex.Message);
        }

        [Fact]
        public void Setup_Does_Not_Override_Preconfigured_Account()
        {
            var lazy = new Lazy<Task<StorageAccountClients>>(() => Task.FromResult(new Mock<StorageAccountClients>().Object));

            var sp = Build(
                new Dictionary<string, string?>(),
                s => s.AddAzureStorageAccount(configure: o => o.Account = lazy));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty);

            Assert.Same(lazy, options.Account);
        }

        [Fact]
        public void AddAzureBlobContainer_Registers_Service_And_Configures_Container()
        {
            var sp = Build(
                new Dictionary<string, string?>(),
                s => s.AddAzureStorageAccount("acct").AddAzureBlobContainer("models", "modelcontainer"));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageBlobOptions>>().Get("models");

            Assert.Equal("modelcontainer", options.ContainerName);
            Assert.Equal(PublicAccessType.None, options.PublicAccessType);
            Assert.IsType<StorageBlob<StorageBlobOptions>>(sp.GetRequiredService<IStorageBlob<StorageBlobOptions>>());
        }

        [Fact]
        public void AddAzureBlobContainer_Binds_Configuration_Section()
        {
            var sp = Build(
                new Dictionary<string, string?>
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
                new Dictionary<string, string?>(),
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
                new Dictionary<string, string?>(),
                s => s.AddAzureStorageAccount().AddAzureTable("t", "mytable"));

            var options = sp.GetRequiredService<IOptionsMonitor<StorageTableOptions>>().Get("t");

            Assert.Equal("mytable", options.TableName);
            Assert.IsType<StorageTable<StorageTableOptions>>(sp.GetRequiredService<IStorageTable<StorageTableOptions>>());
        }

        [Fact]
        public void AddAzureStorageForStaticFiles_Configures_FileProvider_Options()
        {
            var sp = Build(
                new Dictionary<string, string?>(),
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
            Assert.Null(new StorageAccountOptions().Account);
            Assert.Equal("core.windows.net", new StorageAccountOptions().EndpointSuffix);
            Assert.Null(new StorageQueueOptions().VisibilityTimeout);
            Assert.Equal(string.Empty, new StorageTableOptions().TableName);
            Assert.Equal(string.Empty, new StorageFileProviderOptions().RequestPath);
            Assert.False(new StorageFileProviderOptions().EnableDirectoryBrowsing);
        }

        private static TokenCredential Credential(string token)
        {
            var credential = new Mock<TokenCredential>();
            credential.Setup(c => c.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
                .Returns(new ValueTask<AccessToken>(new AccessToken(token, DateTimeOffset.UtcNow.AddHours(1))));
            credential.Setup(c => c.GetToken(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
                .Returns(new AccessToken(token, DateTimeOffset.UtcNow.AddHours(1)));
            return credential.Object;
        }

        private static async Task CallAsync(Func<Task> call)
        {
            try
            {
                await call();
            }
            catch (System.Xml.XmlException)
            {
                // the canned empty response can't be parsed; only the outgoing request matters.
            }
        }

        private static async Task<RecordedRequest> FirstRequestAsync(
            RecordingHandler handler,
            Action<StorageAccountOptions> configure,
            Action<IServiceCollection>? services = null)
        {
            var sp = Build(
                new Dictionary<string, string?>(),
                s =>
                {
                    services?.Invoke(s);
                    s.AddAzureStorageAccount(configure: o =>
                    {
                        configure(o);
                        o.Transport = new HttpClientTransport(new HttpClient(handler));
                    });
                });
            var account = await sp.GetRequiredService<IOptionsMonitor<StorageAccountOptions>>().Get(string.Empty).Account!.Value;

            await CallAsync(() => account.BlobService.GetPropertiesAsync());

            return handler.Requests.First();
        }

        private static ServiceProvider Build(Dictionary<string, string?> settings, Action<IServiceCollection>? configure = null)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
            configure?.Invoke(services);
            return services.BuildServiceProvider();
        }

        private sealed class RecordedRequest
        {
            public string Host { get; set; } = string.Empty;

            public string Query { get; set; } = string.Empty;

            public string? Authorization { get; set; }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            public List<RecordedRequest> Requests { get; } = new List<RecordedRequest>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add(new RecordedRequest
                {
                    Host = request.RequestUri!.Host,
                    Query = request.RequestUri.Query,
                    Authorization = request.Headers.Authorization?.ToString(),
                });

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(string.Empty) });
            }
        }
    }
}
