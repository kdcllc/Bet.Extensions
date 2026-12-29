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
        private readonly object _gate = new object();
        private TokenCredential? _defaultCredential;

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

            var credential = _credential ?? GetDefaultCredential(options);
            var clientOptions = CopyOptions(_clientOptions);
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

        internal virtual TokenCredential CreateDefaultCredential(AzureAuthenticationOptions options)
        {
            var credentialOptions = new DefaultAzureCredentialOptions();
            if (!string.IsNullOrWhiteSpace(options.TenantId))
            {
                credentialOptions.TenantId = options.TenantId;
            }

            return new DefaultAzureCredential(credentialOptions);
        }

        // Copies the injected options so that Create never mutates the shared instance (e.g. its Environment).
        private static ArmClientOptions CopyOptions(ArmClientOptions? source)
        {
            var copy = new ArmClientOptions();
            if (source == null)
            {
                return copy;
            }

            copy.Environment = source.Environment;
            copy.Transport = source.Transport;
            copy.Retry.Delay = source.Retry.Delay;
            copy.Retry.MaxDelay = source.Retry.MaxDelay;
            copy.Retry.MaxRetries = source.Retry.MaxRetries;
            copy.Retry.Mode = source.Retry.Mode;
            copy.Retry.NetworkTimeout = source.Retry.NetworkTimeout;
            copy.Diagnostics.ApplicationId = source.Diagnostics.ApplicationId;
            copy.Diagnostics.IsLoggingEnabled = source.Diagnostics.IsLoggingEnabled;
            copy.Diagnostics.IsDistributedTracingEnabled = source.Diagnostics.IsDistributedTracingEnabled;
            copy.Diagnostics.IsTelemetryEnabled = source.Diagnostics.IsTelemetryEnabled;
            copy.Diagnostics.IsLoggingContentEnabled = source.Diagnostics.IsLoggingContentEnabled;
            return copy;
        }

        private TokenCredential GetDefaultCredential(AzureAuthenticationOptions options)
        {
            lock (_gate)
            {
                return _defaultCredential ??= CreateDefaultCredential(options);
            }
        }
    }
}
