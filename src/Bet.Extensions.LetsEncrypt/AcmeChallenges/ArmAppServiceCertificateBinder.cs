using System;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.ResourceManager.AppService;
using Azure.ResourceManager.AppService.Models;
using Azure.ResourceManager.Resources;

namespace Bet.Extensions.LetsEncrypt.AcmeChallenges
{
    /// <summary>
    /// Azure.ResourceManager.AppService based certificate binding.
    /// </summary>
    public class ArmAppServiceCertificateBinder : IAppServiceCertificateBinder
    {
        private readonly AzureArmClientFactory _factory;

        public ArmAppServiceCertificateBinder()
            : this(new AzureArmClientFactory())
        {
        }

        public ArmAppServiceCertificateBinder(AzureArmClientFactory factory)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        public async Task BindAsync(
            AzureAuthenticationOptions options,
            string resourceGroup,
            string webAppName,
            string hostName,
            byte[] pfx,
            string password,
            CancellationToken cancellationToken = default)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (string.IsNullOrWhiteSpace(resourceGroup))
            {
                throw new ArgumentException("Value is required.", nameof(resourceGroup));
            }

            if (string.IsNullOrWhiteSpace(webAppName))
            {
                throw new ArgumentException("Value is required.", nameof(webAppName));
            }

            if (string.IsNullOrWhiteSpace(hostName))
            {
                throw new ArgumentException("Value is required.", nameof(hostName));
            }

            if (pfx == null)
            {
                throw new ArgumentNullException(nameof(pfx));
            }

            var client = _factory.Create(options);
            var rg = client.GetResourceGroupResource(ResourceGroupResource.CreateResourceIdentifier(options.SubscriptionId, resourceGroup));
            var site = await rg.GetWebSiteAsync(webAppName, cancellationToken).ConfigureAwait(false);

            var certData = new AppCertificateData(site.Value.Data.Location)
            {
                Password = password,
                PfxBlob = pfx,
            };

            var certName = $"{hostName}-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
            var cert = await rg.GetAppCertificates()
                .CreateOrUpdateAsync(WaitUntil.Completed, certName, certData, cancellationToken)
                .ConfigureAwait(false);

            var binding = new HostNameBindingData
            {
                SslState = HostNameBindingSslState.SniEnabled,
                ThumbprintString = cert.Value.Data.ThumbprintString,
            };

            await site.Value.GetSiteHostNameBindings()
                .CreateOrUpdateAsync(WaitUntil.Completed, hostName, binding, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
