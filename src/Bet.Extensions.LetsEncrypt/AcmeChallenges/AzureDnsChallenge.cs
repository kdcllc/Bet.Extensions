using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.LetsEncrypt.Order;

using DnsClient;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bet.Extensions.LetsEncrypt.AcmeChallenges
{
    public class AzureDnsChallenge
    {
        private const string DnsChallengeNameFormat = "_acme-challenge.{0}";
        private const string WildcardRegex = "^\\*\\.";

        private readonly ILookupClient _lookupClient;
        private readonly IAzureDnsClient _dnsClient;
        private readonly ILogger<AzureDnsChallenge> _logger;
        private readonly IOptionsMonitor<AzureAuthenticationOptions> _optionsMonitor;

        public AzureDnsChallenge(
            LookupClient lookupClient,
            IOptionsMonitor<AzureAuthenticationOptions> optionsMonitor,
            ILogger<AzureDnsChallenge> logger)
            : this(lookupClient, optionsMonitor, new ArmDnsClient(), logger)
        {
        }

        public AzureDnsChallenge(
            ILookupClient lookupClient,
            IOptionsMonitor<AzureAuthenticationOptions> optionsMonitor,
            IAzureDnsClient dnsClient,
            ILogger<AzureDnsChallenge> logger)
        {
            _lookupClient = lookupClient ?? throw new ArgumentNullException(nameof(lookupClient));
            _optionsMonitor = optionsMonitor ?? throw new ArgumentNullException(nameof(optionsMonitor));
            _dnsClient = dnsClient ?? throw new ArgumentNullException(nameof(dnsClient));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Gets or sets the delay between DNS propagation checks.
        /// </summary>
        public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(10);

        public async Task DnsAuthorizationAsync(string named, string instanceId, AcmeChallengeResponse challenge, CancellationToken cancellationToken = default)
        {
            if (challenge == null)
            {
                throw new ArgumentNullException(nameof(challenge));
            }

            var options = _optionsMonitor.Get(named);

            var zoneNames = await _dnsClient.ListZoneNamesAsync(options, cancellationToken).ConfigureAwait(false);
            var zoneName = zoneNames
                .Where(x => challenge.Domain.EndsWith(x, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Length)
                .FirstOrDefault()
                ?? throw new InvalidOperationException($"Azure DNS zone \"{challenge.Domain}\" is not found");

            var fullDomainName = GetChallengeDnsName(challenge.Domain);
            var domain = fullDomainName.Replace("." + zoneName, string.Empty);

            _logger.LogInformation("[Azure Dns Update][Started] Domain Name: {domainName}", challenge.Domain);

            await _dnsClient.UpsertTxtRecordAsync(options, zoneName, domain, instanceId, challenge.Token, cancellationToken).ConfigureAwait(false);

            _logger.LogInformation("[Azure DNS Update][Ended] Domain Name: {domainName}", challenge.Domain);

            await CheckDnsChallengeAsync(challenge, fullDomainName, cancellationToken).ConfigureAwait(false);
        }

        public async Task DnsPreconditionAsync(string named, IEnumerable<string> dnsNames, CancellationToken cancellationToken = default)
        {
            if (dnsNames == null)
            {
                throw new ArgumentNullException(nameof(dnsNames));
            }

            var options = _optionsMonitor.Get(named);

            var zones = await _dnsClient.ListZoneNamesAsync(options, cancellationToken).ConfigureAwait(false);
            foreach (var hostName in dnsNames)
            {
                if (!zones.Any(x => hostName.EndsWith(x, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException($"Azure DNS zone \"{hostName}\" is not found");
                }
            }
        }

        private string GetChallengeDnsName(string domain)
        {
            var dnsName = Regex.Replace(domain, WildcardRegex, string.Empty);
            dnsName = string.Format(DnsChallengeNameFormat, dnsName);

            return dnsName;
        }

        private async Task CheckDnsChallengeAsync(AcmeChallengeResponse challengeResult, string fullDomain, CancellationToken cancellationToken)
        {
            var retries = 0;
            var delay = RetryDelay;

            var txtRecords = new List<DnsClient.Protocol.TxtRecord>();

            while (true)
            {
                _logger.LogInformation("[Azure DNS][Update Check] Domain Name: {domainName}", challengeResult.Domain);

                var queryResult = await _lookupClient.QueryAsync(fullDomain, QueryType.TXT, cancellationToken: cancellationToken).ConfigureAwait(false);
                var records = queryResult.Answers
                    .OfType<DnsClient.Protocol.TxtRecord>()
                    .ToArray();

                txtRecords.AddRange(records);

                if (txtRecords.Count > 0
                    && txtRecords.Any(x => x.Text.Contains(challengeResult.Token)))
                {
                    break;
                }

                if (retries > 10)
                {
                    break;
                }

                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);

                retries++;
            }

            if (txtRecords.Count == 0)
            {
                throw new LetsEncryptException($"{challengeResult.Domain} did not resolve.");
            }

            if (!txtRecords.Any(x => x.Text.Contains(challengeResult.Token)))
            {
                throw new LetsEncryptException($"{challengeResult.Domain} value is not correct.");
            }
        }
    }
}
