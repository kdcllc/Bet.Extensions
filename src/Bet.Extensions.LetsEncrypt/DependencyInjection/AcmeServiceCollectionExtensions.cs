using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;
using Bet.Extensions.LetsEncrypt.Account;
using Bet.Extensions.LetsEncrypt.Account.Stores;
using Bet.Extensions.LetsEncrypt.Certificates;
using Bet.Extensions.LetsEncrypt.Certificates.Stores;
using Bet.Extensions.LetsEncrypt.Order;
using Bet.Extensions.LetsEncrypt.Order.Stores;

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection
{
    public static class AcmeServiceCollectionExtensions
    {
        public static ILetsEncryptBuilder AddLetsEncryptClient(
            this IServiceCollection services,
            string name = "")
        {
            var builder = new LetsEncryptBuilder(services, name);

            // Acme Account generic registrations
            builder.Services.TryAddSingleton<IAcmeContextClientFactory, AcmeContextClientFactory>();

            builder.Services.AddSingleton<IAcmeAccountStore, NamedFileAcmeAccountStore>(sp =>
            {
                var options = sp.GetRequiredService<IOptionsMonitor<FileAcmeAccountStoreOptions>>().Get(builder.Name);
                return new NamedFileAcmeAccountStore(builder.Name, Options.Options.Create(options));
            });

            // Acme Order generic registrations
            builder.Services.TryAddSingleton<IAcmeOrderClient, AcmeOrderClient>();

            builder.Services.AddSingleton<IAcmeChallengeStore, NamedInMemoryChallengeStore>(sp =>
            {
                var options = sp.GetRequiredService<IOptionsMonitor<ChallengeStoreOptions>>().Get(builder.Name);
                return new NamedInMemoryChallengeStore(builder.Name, Options.Options.Create(options));
            });

            builder.Services.AddSingleton<IAcmeChallengeStore, NamedFileChallengeStore>(sp =>
            {
                var options = sp.GetRequiredService<IOptionsMonitor<FileChallengeStoreOptions>>().Get(builder.Name);
                return new NamedFileChallengeStore(builder.Name, Options.Options.Create(options));
            });

            // Certificate related generic registrations
            builder.Services.TryAddSingleton<ICertificateValidator, CertificateValidator>();

            builder.Services.AddSingleton<ICertificateStore, FileCertificateStore>(sp =>
            {
                var options = sp.GetRequiredService<IOptionsMonitor<FileCertificateStoreOptions>>().Get(builder.Name);
                return new FileCertificateStore(Options.Options.Create(options));
            });

            return builder;
        }

        // The stores do not expose the client they were created for; these subclasses
        // let each named client select its own instance out of GetServices<T>().
        internal sealed class NamedFileAcmeAccountStore : FileAcmeAccountStore
        {
            public NamedFileAcmeAccountStore(string clientName, IOptions<FileAcmeAccountStoreOptions> options)
                : base(options)
            {
                ClientName = clientName;
            }

            public string ClientName { get; }
        }

        internal sealed class NamedAzureAcmeAccountStore : AzureAcmeAccountStore
        {
            public NamedAzureAcmeAccountStore(string clientName, IOptions<AzureAcmeAccountStoreOptions> options, IStorageBlob<StorageBlobOptions> storage)
                : base(options, storage)
            {
                ClientName = clientName;
            }

            public string ClientName { get; }
        }

        internal sealed class NamedInMemoryChallengeStore : InMemoryChallengeStore
        {
            public NamedInMemoryChallengeStore(string clientName, IOptions<ChallengeStoreOptions> options)
                : base(options)
            {
                ClientName = clientName;
            }

            public string ClientName { get; }
        }

        internal sealed class NamedFileChallengeStore : FileChallengeStore
        {
            public NamedFileChallengeStore(string clientName, IOptions<FileChallengeStoreOptions> options)
                : base(options)
            {
                ClientName = clientName;
            }

            public string ClientName { get; }
        }
    }
}
