using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.ResourceManager;
using Azure.ResourceManager.Dns;
using Azure.ResourceManager.Dns.Models;
using Azure.ResourceManager.Resources;

namespace Bet.Extensions.LetsEncrypt.AcmeChallenges
{
    /// <summary>
    /// Azure.ResourceManager.Dns based implementation: ArmClient → DnsZoneResource → DnsTxtRecordResource.
    /// </summary>
    public class ArmDnsClient : IAzureDnsClient
    {
        internal const string InstanceIdKey = "InstanceId";

        private readonly AzureArmClientFactory _factory;

        public ArmDnsClient()
            : this(new AzureArmClientFactory())
        {
        }

        public ArmDnsClient(AzureArmClientFactory factory)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        public async Task<IReadOnlyList<string>> ListZoneNamesAsync(AzureAuthenticationOptions options, CancellationToken cancellationToken = default)
        {
            var zones = await ListZonesAsync(_factory.Create(options), options, cancellationToken).ConfigureAwait(false);
            return zones.Select(x => x.Data.Name).ToList();
        }

        public async Task UpsertTxtRecordAsync(
            AzureAuthenticationOptions options,
            string zoneName,
            string relativeRecordName,
            string instanceId,
            string token,
            CancellationToken cancellationToken = default)
        {
            var zones = await ListZonesAsync(_factory.Create(options), options, cancellationToken).ConfigureAwait(false);
            var zone = zones.FirstOrDefault(x => string.Equals(x.Data.Name, zoneName, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"Azure DNS zone \"{zoneName}\" is not found");

            DnsTxtRecordData? existing = null;
            try
            {
                var response = await zone.GetDnsTxtRecordAsync(relativeRecordName, cancellationToken).ConfigureAwait(false);
                existing = response.Value.Data;
            }
            catch (RequestFailedException ex) when (ex.Status == 404)
            {
                existing = null;
            }

            var data = existing ?? new DnsTxtRecordData();
            data.TtlInSeconds = 3600;

            if (existing == null
                || !existing.Metadata.TryGetValue(InstanceIdKey, out var current)
                || current != instanceId)
            {
                data.Metadata.Clear();
                data.Metadata[InstanceIdKey] = instanceId;
                data.DnsTxtRecords.Clear();
            }

            var record = new DnsTxtRecordInfo();
            record.Values.Add(token);
            data.DnsTxtRecords.Add(record);

            await zone.GetDnsTxtRecords()
                .CreateOrUpdateAsync(WaitUntil.Completed, relativeRecordName, data, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        private static async Task<List<DnsZoneResource>> ListZonesAsync(ArmClient client, AzureAuthenticationOptions options, CancellationToken cancellationToken)
        {
            var subscription = client.GetSubscriptionResource(SubscriptionResource.CreateResourceIdentifier(options.SubscriptionId));
            var zones = new List<DnsZoneResource>();
            await foreach (var zone in subscription.GetDnsZonesAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
            {
                zones.Add(zone);
            }

            return zones;
        }
    }
}
