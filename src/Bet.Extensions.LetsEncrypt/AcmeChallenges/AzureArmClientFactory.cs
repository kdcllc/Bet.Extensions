using System;

using Azure.Core;
using Azure.Identity;
using Azure.ResourceManager;

namespace Bet.Extensions.LetsEncrypt.AcmeChallenges
{
    /// <summary>
    /// Builds <see cref="ArmClient"/> instances from <see cref="AzureAuthenticationOptions"/> using a <see cref="TokenCredential"/>.
    /// </summary>
    public class AzureArmClientFactory
    {
        private readonly TokenCredential? _credential;
        private readonly ArmClientOptions? _clientOptions;

        public AzureArmClientFactory()
        {
        }

        public AzureArmClientFactory(TokenCredential credential, ArmClientOptions? clientOptions = null)
        {
            _credential = credential ?? throw new ArgumentNullException(nameof(credential));
            _clientOptions = clientOptions;
        }

        public virtual ArmClient Create(AzureAuthenticationOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var credential = _credential ?? CreateDefaultCredential(options);
            var clientOptions = _clientOptions ?? new ArmClientOptions();
            clientOptions.Environment ??= GetEnvironment(options.AzureCloudInstance);

            return string.IsNullOrWhiteSpace(options.SubscriptionId)
                ? new ArmClient(credential, default, clientOptions)
                : new ArmClient(credential, options.SubscriptionId, clientOptions);
        }

        public static ArmEnvironment GetEnvironment(string? cloud)
        {
            switch (cloud)
            {
                case null:
                case "":
                case "AzurePublic":
                case "AzureGlobalCloud":
                    return ArmEnvironment.AzurePublicCloud;
                case "AzureChina":
                case "AzureChinaCloud":
                    return ArmEnvironment.AzureChina;
                case "AzureUsGovernment":
                case "AzureUSGovernment":
                    return ArmEnvironment.AzureGovernment;
                default:
                    throw new ArgumentOutOfRangeException(nameof(cloud), cloud, "Unsupported Azure cloud instance.");
            }
        }

        private static TokenCredential CreateDefaultCredential(AzureAuthenticationOptions options)
        {
            var credentialOptions = new DefaultAzureCredentialOptions();
            if (!string.IsNullOrWhiteSpace(options.TenantId))
            {
                credentialOptions.TenantId = options.TenantId;
            }

            return new DefaultAzureCredential(credentialOptions);
        }
    }
}
