using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Bet.Extensions.LetsEncrypt.AcmeChallenges
{
    /// <summary>
    /// Seam over Azure DNS operations so the ACME DNS-01 flow can be tested offline.
    /// </summary>
    public interface IAzureDnsClient
    {
        Task<IReadOnlyList<string>> ListZoneNamesAsync(AzureAuthenticationOptions options, CancellationToken cancellationToken = default);

        /// <summary>
        /// Creates or updates a TXT record set (<paramref name="relativeRecordName"/> inside <paramref name="zoneName"/>).
        /// </summary>
        Task UpsertTxtRecordAsync(
            AzureAuthenticationOptions options,
            string zoneName,
            string relativeRecordName,
            string instanceId,
            string token,
            CancellationToken cancellationToken = default);
    }
}
