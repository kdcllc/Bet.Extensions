using System;

using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Security.KeyVault.Secrets;

using Microsoft.Extensions.Configuration;

namespace Bet.Extensions.AzureVault
{
    /// <summary>
    /// Manager for loading all keys that are not prefixed with an environment.
    /// </summary>
    public class PrefixExcludingKeyVaultSecretManager : KeyVaultSecretManager
    {
        private readonly Environments _envronments;

        public PrefixExcludingKeyVaultSecretManager(Environments envronments)
        {
            _envronments = envronments ?? throw new ArgumentNullException(nameof(envronments));
        }

        public override bool Load(SecretProperties secret)
        {
            // Load a vault secret when its secret name is not prefixed
            // with a known environment name.
            var secretName = secret.Name;

            var envIndex = secretName.IndexOf("--", StringComparison.Ordinal);

            if (envIndex > -1)
            {
                var env = secretName.Substring(0, envIndex);

                return !_envronments.ContainsValue(env);
            }

            return true;
        }

        public override string GetKey(KeyVaultSecret secret)
        {
            // Replace two dashes in any name with the KeyDelimiter, which is the
            // delimiter used in configuration (usually a colon). Azure
            // Key Vault doesn't allow a colon in secret names.
            return secret.Name.Replace("--", ConfigurationPath.KeyDelimiter);
        }
    }
}
