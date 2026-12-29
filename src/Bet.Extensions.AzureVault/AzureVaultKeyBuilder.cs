using System;
using System.Linq;
using System.Threading.Tasks;

using Azure.Core;
using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;

using Bet.Extensions;
using Bet.Extensions.AzureVault;
using Bet.Extensions.Options;

using Polly;
using Polly.Retry;

namespace Microsoft.Extensions.Configuration
{
    /// <summary>
    /// Adds Azure Key Vault configuration sources. Authentication uses <see cref="DefaultAzureCredential"/>,
    /// a user assigned managed identity (when only the client id is configured) or a client secret.
    /// </summary>
    public static class AzureVaultKeyBuilder
    {
        private const string SourceTypeName = "AzureKeyVaultConfigurationSource";

        /// <summary>
        /// Test seam. When set it creates the <see cref="SecretClient"/> instead of the default factory.
        /// </summary>
        internal static Func<Uri, TokenCredential, SecretClient>? SecretClientFactory { get; set; }

        /// <summary>
        /// Test seam. Computes the delay before retry attempt n (0-based). The default is 3^(n+1) seconds.
        /// </summary>
        internal static Func<int, TimeSpan> RetryDelay { get; set; } = attempt => TimeSpan.FromSeconds(Math.Pow(3, attempt + 1));

        /// <summary>
        /// Adds Azure Key Vault with developer tooling authentication in the Development and managed identity in production.
        /// If that authentication fails it falls back to the Client Id, Client Secret and Tenant Id if specified in the configuration.
        /// </summary>
        /// <param name="builder">The <see cref="IConfigurationBuilder"/> builder.</param>
        /// <param name="hostingEnviromentName">The name of the environment retrieved from the Hosting Provider.</param>
        /// <param name="usePrefix">The prefix like dev,qa,prod.</param>
        /// <param name="tokenAuthRetry">The default value for the retry is 2.</param>
        /// <param name="sectionName">The name of the Azure Key Vault Configuration Section. The default is 'AzureVault'.</param>
        /// <param name="reloadInterval">The reload interval for the Azure Key Vault.</param>
        /// <param name="enviroments">The conversion for HostEnvironment:Prefix. The default is null.</param>
        /// <returns>The built configuration.</returns>
        public static IConfigurationRoot AddAzureKeyVault(
            this IConfigurationBuilder builder,
            string hostingEnviromentName,
            bool usePrefix = true,
            int tokenAuthRetry = 2,
            string sectionName = "AzureVault",
            TimeSpan? reloadInterval = null,
            Environments? enviroments = null)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            if (usePrefix && hostingEnviromentName == null)
            {
                throw new ArgumentNullException(nameof(hostingEnviromentName));
            }

            var config = builder.Build();
            var options = config.Bind<AzureVaultOptions>(sectionName);
            enviroments ??= new Environments();

            string? prefix = string.Empty;
            if (usePrefix)
            {
                enviroments.TryGetValue(hostingEnviromentName!, out prefix);
            }

            if (!string.IsNullOrWhiteSpace(options?.BaseUrl))
            {
                try
                {
                    var baseUri = new Uri(options!.BaseUrl!);
                    var credential = CreateCredential(options, preferClientSecret: false);
                    var pipeline = CreateRetryPipeline(tokenAuthRetry);

                    return pipeline.Execute(() =>
                    {
                        RemoveVaultSources(builder);
                        AddSources(builder, baseUri, credential, prefix, enviroments, reloadInterval, useDefaultWhenNoPrefix: true);
                        return builder.Build();
                    });
                }
                catch (Exception)
                {
                    RemoveVaultSources(builder);
                }
            }

            if (options != null
                && !string.IsNullOrWhiteSpace(options.BaseUrl)
                && !string.IsNullOrWhiteSpace(options.ClientId)
                && !string.IsNullOrWhiteSpace(options.ClientSecret)
                && !string.IsNullOrWhiteSpace(options.TenantId)
                && Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var fallbackUri))
            {
                var credential = CreateCredential(options, preferClientSecret: true);

                AddSources(builder, fallbackUri, credential, prefix, enviroments, reloadInterval, useDefaultWhenNoPrefix: true);
            }

            return builder.Build();
        }

        /// <summary>
        /// Adds Azure Key Vaults with developer tooling or managed identity authentication only.
        /// </summary>
        /// <param name="builder">The <see cref="IConfigurationBuilder"/> configuration builder instance.</param>
        /// <param name="keyVaultEndpoints">The default Azure Key Vaults values separated by ';'.</param>
        /// <param name="usePrefix">The default is true. It adds prefixed values from the vault.</param>
        /// <param name="hostingEnviromentName">The hosting environment that is matched to 'dev, stage or prod'.</param>
        /// <param name="reloadInterval">The reload interval for the Azure Key Vault.</param>
        /// <param name="enviroments">The conversion for HostEnvironment:Prefix. The default is null.</param>
        /// <returns>The built configuration.</returns>
        public static IConfigurationRoot AddAzureKeyVaults(
            this IConfigurationBuilder builder,
            string keyVaultEndpoints,
            bool usePrefix = true,
            string? hostingEnviromentName = null,
            TimeSpan? reloadInterval = null,
            Environments? enviroments = null)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            if (!string.IsNullOrEmpty(keyVaultEndpoints))
            {
                enviroments ??= new Environments();

                string? prefix = string.Empty;
                if (usePrefix && hostingEnviromentName != null)
                {
                    enviroments.TryGetValue(hostingEnviromentName, out prefix);
                }

                var credential = new DefaultAzureCredential();

                foreach (var splitEndpoint in keyVaultEndpoints.Split(';'))
                {
                    AddSources(builder, new Uri(splitEndpoint), credential, prefix, enviroments, reloadInterval, useDefaultWhenNoPrefix: false);
                }
            }

            return builder.Build();
        }

        internal static TokenCredential CreateCredential(AzureVaultOptions options, bool preferClientSecret)
        {
            var hasId = !string.IsNullOrWhiteSpace(options.ClientId);

            if (preferClientSecret
                && hasId
                && !string.IsNullOrWhiteSpace(options.ClientSecret)
                && !string.IsNullOrWhiteSpace(options.TenantId))
            {
                return new ClientSecretCredential(options.TenantId, options.ClientId, options.ClientSecret!.FromBase64String());
            }

            if (hasId && string.IsNullOrWhiteSpace(options.ClientSecret))
            {
                return new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(options.ClientId));
            }

            return new DefaultAzureCredential();
        }

        private static void AddSources(
            IConfigurationBuilder builder,
            Uri vaultUri,
            TokenCredential credential,
            string? prefix,
            Environments enviroments,
            TimeSpan? reloadInterval,
            bool useDefaultWhenNoPrefix)
        {
            var client = SecretClientFactory != null
                ? SecretClientFactory(vaultUri, credential)
                : new SecretClient(vaultUri, credential);

            // load values that are not specific to the environment.
            builder.AddAzureKeyVault(client, new AzureKeyVaultConfigurationOptions
            {
                Manager = new PrefixExcludingKeyVaultSecretManager(enviroments),
                ReloadInterval = reloadInterval
            });

            if (!string.IsNullOrEmpty(prefix))
            {
                builder.AddAzureKeyVault(client, new AzureKeyVaultConfigurationOptions
                {
                    Manager = new PrefixKeyVaultSecretManager(prefix!),
                    ReloadInterval = reloadInterval
                });
            }
            else if (useDefaultWhenNoPrefix)
            {
                builder.AddAzureKeyVault(client, new AzureKeyVaultConfigurationOptions
                {
                    Manager = new KeyVaultSecretManager(),
                    ReloadInterval = reloadInterval
                });
            }
        }

        private static ResiliencePipeline<IConfigurationRoot> CreateRetryPipeline(int retries)
        {
            if (retries <= 0)
            {
                return ResiliencePipeline<IConfigurationRoot>.Empty;
            }

            return new ResiliencePipelineBuilder<IConfigurationRoot>()
                .AddRetry(new RetryStrategyOptions<IConfigurationRoot>
                {
                    MaxRetryAttempts = retries,

                    // CredentialUnavailableException derives from AuthenticationFailedException.
                    ShouldHandle = new PredicateBuilder<IConfigurationRoot>().Handle<AuthenticationFailedException>(),
                    DelayGenerator = args => new ValueTask<TimeSpan?>(RetryDelay(args.AttemptNumber))
                })
                .Build();
        }

        private static void RemoveVaultSources(IConfigurationBuilder builder)
        {
            var found = builder.Sources
                .Where(x => x.GetType().FullName!.Contains(SourceTypeName))
                .ToList();

            foreach (var item in found)
            {
                builder.Sources.Remove(item);
            }
        }
    }
}
