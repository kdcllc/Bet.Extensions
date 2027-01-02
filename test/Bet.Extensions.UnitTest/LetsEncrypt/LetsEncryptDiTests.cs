using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;
using Bet.Extensions.LetsEncrypt.Account;
using Bet.Extensions.LetsEncrypt.Account.Stores;
using Bet.Extensions.LetsEncrypt.AcmeChallenges;
using Bet.Extensions.LetsEncrypt.Certificates;
using Bet.Extensions.LetsEncrypt.Certificates.Stores;
using Bet.Extensions.LetsEncrypt.Order;
using Bet.Extensions.LetsEncrypt.Order.Stores;
using Certes;
using DnsClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace Bet.Extensions.UnitTest.LetsEncrypt
{
    public class LetsEncryptDiTests
    {
        [Fact]
        public void Builder_Null_Services_Throws_And_Exposes_Name()
        {
            Assert.Throws<ArgumentNullException>(() => new LetsEncryptBuilder(null, "x"));
            var services = new ServiceCollection();
            var b = new LetsEncryptBuilder(services, "x");
            Assert.Same(services, b.Services);
            Assert.Equal("x", b.Name);
        }

        [Fact]
        public void AddLetsEncryptClient_Registers_Core_Services()
        {
            var services = LetsEncryptTestHelpers.CreateServices();
            var builder = services.AddLetsEncryptClient("n");
            Assert.Equal("n", builder.Name);

            Assert.Contains(services, d => d.ServiceType == typeof(IAcmeContextClientFactory) && d.ImplementationType == typeof(AcmeContextClientFactory));
            Assert.Contains(services, d => d.ServiceType == typeof(IAcmeOrderClient) && d.ImplementationType == typeof(AcmeOrderClient));
            Assert.Contains(services, d => d.ServiceType == typeof(ICertificateValidator) && d.ImplementationType == typeof(CertificateValidator));
            Assert.Equal(1, services.Count(d => d.ServiceType == typeof(IAcmeAccountStore)));
            Assert.Equal(2, services.Count(d => d.ServiceType == typeof(IAcmeChallengeStore)));
            Assert.Equal(1, services.Count(d => d.ServiceType == typeof(ICertificateStore)));
        }

        [Fact]
        public void AddLetsEncryptClient_Is_Idempotent_For_TryAdd_Services()
        {
            var services = LetsEncryptTestHelpers.CreateServices();
            services.AddLetsEncryptClient("a");
            services.AddLetsEncryptClient("b");
            Assert.Single(services, d => d.ServiceType == typeof(IAcmeOrderClient));
        }

        [Fact]
        public void File_Stores_Resolve_With_Configured_RootPaths()
        {
            var services = LetsEncryptTestHelpers.CreateServices();
            services.AddLetsEncryptClient("n")
                .ConfigureAcmeAccountWithFileStore(rootPath: "/acct")
                .ConfigureAcmeOrderWithFileStore(rootPath: "/chal")
                .ConfigureCertificateWithFileStore(rootPath: "/cert");
            using var sp = services.BuildServiceProvider();

            var monitor = sp.GetRequiredService<IOptionsMonitor<FileAcmeAccountStoreOptions>>();
            Assert.Equal("/acct", monitor.Get("n").RootPath);
            Assert.True(monitor.Get("n").Configured);
            Assert.Equal("/chal", sp.GetRequiredService<IOptionsMonitor<FileChallengeStoreOptions>>().Get("n").RootPath);
            var cert = sp.GetRequiredService<IOptionsMonitor<FileCertificateStoreOptions>>().Get("n");
            Assert.Equal("/cert", cert.RootPath);
            Assert.Equal("n", cert.NamedOption);

            Assert.Contains(sp.GetServices<IAcmeAccountStore>(), x => x is FileAcmeAccountStore s && s.Configured);
            Assert.Contains(sp.GetServices<IAcmeChallengeStore>(), x => x is FileChallengeStore s && s.Configured);
            Assert.Contains(sp.GetServices<ICertificateStore>(), x => x is FileCertificateStore s && s.Configured && s.NamedOption == "n");
        }

        [Fact]
        public void File_Stores_Default_RootPaths_Are_Under_Acme_Folder()
        {
            var services = LetsEncryptTestHelpers.CreateServices();
            services.AddLetsEncryptClient("n")
                .ConfigureAcmeAccountWithFileStore()
                .ConfigureAcmeOrderWithFileStore()
                .ConfigureCertificateWithFileStore();
            using var sp = services.BuildServiceProvider();

            Assert.EndsWith(Path.Combine(".acme", "accounts"), sp.GetRequiredService<IOptionsMonitor<FileAcmeAccountStoreOptions>>().Get("n").RootPath);
            Assert.EndsWith(Path.Combine(".acme", "challenges"), sp.GetRequiredService<IOptionsMonitor<FileChallengeStoreOptions>>().Get("n").RootPath);
            Assert.EndsWith(".acme", sp.GetRequiredService<IOptionsMonitor<FileCertificateStoreOptions>>().Get("n").RootPath);
        }

        [Fact]
        public void Options_Bind_From_Configuration_And_Configure_Callback_Runs()
        {
            var settings = new Dictionary<string, string>
            {
                { "LetsEncrypt:AcmeAccount:Email", "me@example.com" },
                { "LetsEncrypt:AcmeAccount:UseStaging", "true" },
                { "LetsEncrypt:AcmeAccount:Domains:0", "example.com" },
                { "LetsEncrypt:AcmeOrder:ValidationRetry", "7" },
                { "LetsEncrypt:Certificate:CertificatePassword", "pw" },
            };
            var services = LetsEncryptTestHelpers.CreateServices(settings);
            var called = false;
            services.AddLetsEncryptClient("n")
                .ConfigureAcmeAccountWithFileStore(rootPath: "/a", configure: (o, sp) => called = true)
                .ConfigureAcmeOrderWithInMemoryStore()
                .ConfigureCertificateWithFileStore(rootPath: "/c");
            using var sp = services.BuildServiceProvider();

            var account = sp.GetRequiredService<IOptionsMonitor<AcmeAccountOptions>>().Get("n");
            Assert.True(called);
            Assert.Equal("me@example.com", account.Email);
            Assert.Equal(new[] { "example.com" }, account.Domains);
            Assert.Equal(Certes.Acme.WellKnownServers.LetsEncryptStagingV2, account.LetsEncryptUri);
            Assert.Equal(7, sp.GetRequiredService<IOptionsMonitor<AcmeOrderOptions>>().Get("n").ValidationRetry);
            Assert.Equal("pw", sp.GetRequiredService<IOptionsMonitor<CertificateOptions>>().Get("n").CertificatePassword);
        }

        [Fact]
        public void AcmeAccountOptions_LetsEncryptUri_Switches_On_Staging()
        {
            Assert.Equal(Certes.Acme.WellKnownServers.LetsEncryptV2, new AcmeAccountOptions().LetsEncryptUri);
            Assert.Equal(Certes.Acme.WellKnownServers.LetsEncryptStagingV2, new AcmeAccountOptions { UseStaging = true }.LetsEncryptUri);
        }

        [Fact]
        public void InMemory_Order_Store_Registers_Configured_Challenge_Options()
        {
            var services = LetsEncryptTestHelpers.CreateServices();
            services.AddLetsEncryptClient("n").ConfigureAcmeOrderWithInMemoryStore();
            using var sp = services.BuildServiceProvider();

            Assert.True(sp.GetRequiredService<IOptionsMonitor<ChallengeStoreOptions>>().Get("n").Configured);
            sp.GetRequiredService<IOptionsMonitor<AcmeOrderOptions>>().Get("n");
            Assert.Contains(sp.GetServices<IAcmeChallengeStore>(), x => x is InMemoryChallengeStore s && s.Configured);
        }

        [Fact]
        public void Azure_Registrations_Configure_Store_Options_And_Blob_Services()
        {
            var services = LetsEncryptTestHelpers.CreateServices();
            services.AddLetsEncryptClient("n")
                .ConfigureAcmeAccountWitAzureStorageStore()
                .ConfigureCertificateWithAzureStorageStore();

            Assert.Contains(services, d => d.ServiceType == typeof(IStorageBlob<StorageBlobOptions>));

            using var sp = services.BuildServiceProvider();
            var acct = sp.GetRequiredService<IOptionsMonitor<AzureAcmeAccountStoreOptions>>().Get("n");
            Assert.Equal("n", acct.NamedOption);
            Assert.True(acct.Configured);
            var cert = sp.GetRequiredService<IOptionsMonitor<AzureCertificateStoreOptions>>().Get("n");
            Assert.Equal("n", cert.NamedOption);
            Assert.True(cert.Configured);
        }

        [Fact]
        public void File_Only_Client_Resolves_Stores_Without_Azure_Storage()
        {
            var services = CreateServicesWithoutStorage();
            services.AddLetsEncryptClient("n")
                .ConfigureAcmeAccountWithFileStore(rootPath: "/acct")
                .ConfigureAcmeOrderWithFileStore(rootPath: "/chal")
                .ConfigureCertificateWithFileStore(rootPath: "/cert");
            using var sp = services.BuildServiceProvider();

            Assert.IsAssignableFrom<FileAcmeAccountStore>(sp.GetRequiredService<IOptionsMonitor<AcmeAccountOptions>>().Get("n").AccountStore);
            Assert.IsAssignableFrom<FileChallengeStore>(sp.GetRequiredService<IOptionsMonitor<AcmeOrderOptions>>().Get("n").ChallengesStore);
            Assert.Contains(sp.GetServices<ICertificateStore>(), x => x is FileCertificateStore s && s.NamedOption == "n");
        }

        [Fact]
        public async Task Named_Clients_Get_Their_Own_Account_And_Challenge_Stores()
        {
            var rootA = LetsEncryptTestHelpers.NewTempDir();
            var rootB = LetsEncryptTestHelpers.NewTempDir();
            try
            {
                var services = CreateServicesWithoutStorage();
                foreach (var (name, root) in new[] { ("a", rootA), ("b", rootB) })
                {
                    services.AddLetsEncryptClient(name)
                        .ConfigureAcmeAccountWithFileStore(rootPath: Path.Combine(root, "acct"))
                        .ConfigureAcmeOrderWithFileStore(rootPath: Path.Combine(root, "chal"));
                }

                using var sp = services.BuildServiceProvider();

                foreach (var (name, root) in new[] { ("a", rootA), ("b", rootB) })
                {
                    await sp.GetRequiredService<IOptionsMonitor<AcmeAccountOptions>>().Get(name).AccountStore
                        .SaveAsync(KeyFactory.NewKey(Certes.KeyAlgorithm.ES256), name + ".key", CancellationToken.None);
                    await sp.GetRequiredService<IOptionsMonitor<AcmeOrderOptions>>().Get(name).ChallengesStore
                        .SaveAsync("token", name + ".chal", CancellationToken.None);

                    Assert.True(File.Exists(Path.Combine(root, "acct", name + ".key")));
                    Assert.True(File.Exists(Path.Combine(root, "chal", name + ".chal")));
                }
            }
            finally
            {
                Directory.Delete(rootA, true);
                Directory.Delete(rootB, true);
            }
        }

        [Fact]
        public void Azure_Client_Resolves_Azure_Stores_At_Runtime()
        {
            var services = LetsEncryptTestHelpers.CreateServices();
            services.AddLetsEncryptClient("n")
                .ConfigureAcmeAccountWitAzureStorageStore()
                .ConfigureCertificateWithAzureStorageStore();
            using var sp = services.BuildServiceProvider();

            var store = sp.GetRequiredService<IOptionsMonitor<AcmeAccountOptions>>().Get("n").AccountStore;

            Assert.IsAssignableFrom<AzureAcmeAccountStore>(store);
            Assert.True(store.Configured);

            // read reflectively so this also compiles against older sources.
            var clientName = store.GetType().GetProperty("ClientName");
            Assert.NotNull(clientName);
            Assert.Equal("n", clientName!.GetValue(store));

            Assert.Contains(sp.GetServices<ICertificateStore>(), x => x is AzureCertificateStore);
        }

        [Fact]
        public void AddDnsChallengeResponse_Registers_Challenge_And_Binds_Auth_Options()
        {
            var settings = new Dictionary<string, string>
            {
                { "LetsEncrypt:AzureAuthentication:TenantId", "tenant" },
                { "LetsEncrypt:AzureAuthentication:SubscriptionId", "sub" },
            };
            var services = LetsEncryptTestHelpers.CreateServices(settings);
            services.AddLetsEncryptClient("n").AddDnsChallengeResponse(configure: o => o.AzureCloudInstance = "Custom");
            using var sp = services.BuildServiceProvider();

            var opts = sp.GetRequiredService<IOptionsMonitor<AzureAuthenticationOptions>>().Get("n");
            Assert.Equal("tenant", opts.TenantId);
            Assert.Equal("sub", opts.SubscriptionId);
            Assert.Equal("Custom", opts.AzureCloudInstance);
            Assert.Contains(services, d => d.ServiceType == typeof(AzureDnsChallenge) && d.Lifetime == ServiceLifetime.Scoped);
            using var scope = sp.CreateScope();
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<AzureDnsChallenge>());
            Assert.Equal("AzurePublic", new AzureAuthenticationOptions().AzureCloudInstance);
        }

        [Fact]
        public void AzureDnsChallenge_Ctor_Null_Args_Throw()
        {
            var monitor = Mock.Of<IOptionsMonitor<AzureAuthenticationOptions>>();
            var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger<AzureDnsChallenge>.Instance;
            Assert.Throws<ArgumentNullException>(() => new AzureDnsChallenge(null, monitor, logger));
            Assert.Throws<ArgumentNullException>(() => new AzureDnsChallenge(new LookupClient(), monitor, null));
        }

        [Fact]
        public async Task ContextFactory_Without_Account_Store_Throws()
        {
            var monitor = new Mock<IOptionsMonitor<AcmeAccountOptions>>();
            monitor.Setup(x => x.Get("n")).Returns(new AcmeAccountOptions { Domains = { "a.com" } });
            var factory = new AcmeContextClientFactory(monitor.Object);

            var ex = await Assert.ThrowsAsync<NullReferenceException>(() => factory.GetContext("n", CancellationToken.None));
            Assert.Contains("AccountStore", ex.Message);
        }

        [Fact]
        public async Task ContextFactory_Uses_Stored_Key_And_Caches_Context()
        {
            var root = LetsEncryptTestHelpers.NewTempDir();
            try
            {
                var key = KeyFactory.NewKey(Certes.KeyAlgorithm.ES256);
                await new FileAcmeAccountStore(MsOptions.Create(new FileAcmeAccountStoreOptions { RootPath = root }))
                    .SaveAsync(key, "a.com", CancellationToken.None);

                var settings = new Dictionary<string, string> { { "LetsEncrypt:AcmeAccount:Domains:0", "a.com" } };
                var services = LetsEncryptTestHelpers.CreateServices(settings);
                services.AddLetsEncryptClient("n").ConfigureAcmeAccountWithFileStore(rootPath: root);
                using var sp = services.BuildServiceProvider();

                var factory = sp.GetRequiredService<IAcmeContextClientFactory>();
                var ctx1 = await factory.GetContext("n", CancellationToken.None);
                var ctx2 = await factory.GetContext("n", CancellationToken.None);

                Assert.Same(ctx1, ctx2);
                Assert.Equal(key.ToPem(), ctx1.AccountKey.ToPem());
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static ServiceCollection CreateServicesWithoutStorage()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build());
            return services;
        }
    }
}
