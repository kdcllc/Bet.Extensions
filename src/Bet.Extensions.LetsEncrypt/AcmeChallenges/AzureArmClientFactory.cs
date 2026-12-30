using System;
using System.Collections.Concurrent;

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
        private readonly ConcurrentDictionary<string, TokenCredential> _defaultCredentials = new ConcurrentDictionary<string, TokenCredential>();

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
            var clientOptions = ResolveClientOptions(GetEnvironment(options.AzureCloudInstance));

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

        // Injected options are used unchanged when they already carry an Environment, or when the requested
        // cloud is the public default. Only a cloud override builds a new options instance; that copy carries
        // the transport, retry policy and diagnostics settings, but NOT per-call policies added with AddPolicy.
        internal ArmClientOptions ResolveClientOptions(ArmEnvironment environment)
        {
            var source = _clientOptions;
            if (source == null)
            {
                return new ArmClientOptions { Environment = environment };
            }

            if (source.Environment != null || environment == ArmEnvironment.AzurePublicCloud)
            {
                return source;
            }

            var copy = new ArmClientOptions { Environment = environment, Transport = source.Transport, RetryPolicy = source.RetryPolicy };
            copy.Retry.Delay = source.Retry.Delay;
            copy.Retry.MaxDelay = source.Retry.MaxDelay;
            copy.Retry.MaxRetries = source.Retry.MaxRetries;
            copy.Retry.Mode = source.Retry.Mode;
            copy.Retry.NetworkTimeout = source.Retry.NetworkTimeout;
            copy.Diagnostics.LoggedContentSizeLimit = source.Diagnostics.LoggedContentSizeLimit;
            copy.Diagnostics.ApplicationId = source.Diagnostics.ApplicationId;
            copy.Diagnostics.IsLoggingEnabled = source.Diagnostics.IsLoggingEnabled;
            copy.Diagnostics.IsDistributedTracingEnabled = source.Diagnostics.IsDistributedTracingEnabled;
            copy.Diagnostics.IsTelemetryEnabled = source.Diagnostics.IsTelemetryEnabled;
            copy.Diagnostics.IsLoggingContentEnabled = source.Diagnostics.IsLoggingContentEnabled;
            copy.Diagnostics.LoggedHeaderNames.Clear();
            foreach (var h in source.Diagnostics.LoggedHeaderNames)
            {
                copy.Diagnostics.LoggedHeaderNames.Add(h);
            }

            copy.Diagnostics.LoggedQueryParameters.Clear();
            foreach (var q in source.Diagnostics.LoggedQueryParameters)
            {
                copy.Diagnostics.LoggedQueryParameters.Add(q);
            }

            return copy;
        }

        private TokenCredential GetDefaultCredential(AzureAuthenticationOptions options)
        {
            return _defaultCredentials.GetOrAdd(options.TenantId ?? string.Empty, _ => CreateDefaultCredential(options));
        }
    }
}
