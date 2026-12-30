using System;

namespace Bet.Extensions.AzureAppConfiguration.Options
{
    public class AzureAppConfigConnectOptions
    {
        /// <summary>
        /// The connection string to Azure App Configuration store. If present then it is used.
        /// The default is null.
        /// </summary>
        public string? ConnectionString { get; set; }

        /// <summary>
        /// The Azure App Configuration store Endpoint URI.
        /// It requires utilization of Microsoft Managed Identity setup.
        /// Authentication uses DefaultAzureCredential, which for local development picks up Azure CLI,
        /// Visual Studio or environment credentials.
        /// </summary>
        public Uri? Endpoint { get; set; } = default;

        /// <summary>
        /// HttpClient retries.
        /// </summary>
        public int MaxRetries { get; set; } = 5;
    }
}
