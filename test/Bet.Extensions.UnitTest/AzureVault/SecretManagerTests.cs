using System.Collections.Generic;

using Bet.Extensions.AzureVault;

using Azure.Security.KeyVault.Secrets;


using Xunit;

namespace Bet.Extensions.UnitTest.AzureVault
{
    public class SecretManagerTests
    {
        [Theory]
        [InlineData("dev--Key", true)]
        [InlineData("dev--A--B", true)]
        [InlineData("prod--Key", false)]
        [InlineData("Key", false)]
        [InlineData("devx--Key", false)]
        public void Prefix_Manager_Load_Filters_By_Prefix(string name, bool expected)
        {
            var manager = new PrefixKeyVaultSecretManager("dev");

            Assert.Equal(expected, manager.Load(Item(name)));
        }

        [Theory]
        [InlineData("dev--Key", "Key")]
        [InlineData("dev--Section--Key", "Section:Key")]
        public void Prefix_Manager_GetKey_Strips_Prefix_And_Maps_Delimiter(string name, string expected)
        {
            var manager = new PrefixKeyVaultSecretManager("dev");

            Assert.Equal(expected, manager.GetKey(Bundle(name)));
        }

        [Theory]
        [InlineData("Key", true)]
        [InlineData("Section--Key", true)]
        [InlineData("dev--Key", false)]
        [InlineData("prod--Key", false)]
        [InlineData("other--Key", true)]
        public void PrefixExcluding_Manager_Load_Skips_Environment_Prefixed_Secrets(string name, bool expected)
        {
            var manager = new PrefixExcludingKeyVaultSecretManager(Envs());

            Assert.Equal(expected, manager.Load(Item(name)));
        }

        [Fact]
        public void PrefixExcluding_Manager_Loads_Everything_With_No_Environments()
        {
            var manager = new PrefixExcludingKeyVaultSecretManager(NoEnvs());

            Assert.True(manager.Load(Item("dev--Key")));
        }

        [Theory]
        [InlineData("Key", "Key")]
        [InlineData("Section--Key", "Section:Key")]
        [InlineData("A--B--C", "A:B:C")]
        public void PrefixExcluding_Manager_GetKey_Maps_Double_Dash_To_Colon(string name, string expected)
        {
            var manager = new PrefixExcludingKeyVaultSecretManager(Envs());

            Assert.Equal(expected, manager.GetKey(Bundle(name)));
        }

        private static SecretProperties Item(string name) => SecretModelFactory.SecretProperties(id: new System.Uri($"https://kv.vault.azure.net/secrets/{name}"), name: name);

        private static KeyVaultSecret Bundle(string name) => SecretModelFactory.KeyVaultSecret(SecretModelFactory.SecretProperties(id: new System.Uri($"https://kv.vault.azure.net/secrets/{name}/abc"), name: name), "v");

        private static Environments NoEnvs()
        {
            var envs = new Environments();
            envs.Clear();
            return envs;
        }

        private static Environments Envs() => new Environments();
    }
}
