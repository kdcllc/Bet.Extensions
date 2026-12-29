using System.Threading;
using System.Threading.Tasks;

namespace Bet.Extensions.LetsEncrypt.AcmeChallenges
{
    /// <summary>
    /// Seam over Azure App Service certificate operations so they can be mocked offline.
    /// </summary>
    public interface IAppServiceCertificateBinder
    {
        /// <summary>
        /// Uploads the PFX certificate to the App Service resource group and binds it (SNI SSL) to <paramref name="hostName"/> on the web app.
        /// </summary>
        Task BindAsync(
            AzureAuthenticationOptions options,
            string resourceGroup,
            string webAppName,
            string hostName,
            byte[] pfx,
            string password,
            CancellationToken cancellationToken = default);
    }
}
