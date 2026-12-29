using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

using Bet.Extensions.Options;

using Microsoft.Extensions.Configuration;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureVault
{
    public class AzureVaultOptionsTests
    {
        [Fact]
        public void Binding_From_Configuration_Populates_All_Properties()
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
            {
                { "AzureVault:BaseUrl", "https://kv.vault.azure.net/" },
                { "AzureVault:ClientId", "11111111-2222-3333-4444-555555555555" },
                { "AzureVault:ClientSecret", "c2VjcmV0" },
            }).Build();

            var options = new AzureVaultOptions();
            config.GetSection("AzureVault").Bind(options);

            Assert.Equal("https://kv.vault.azure.net/", options.BaseUrl);
            Assert.Equal("11111111-2222-3333-4444-555555555555", options.ClientId);
            Assert.Equal("c2VjcmV0", options.ClientSecret);
        }

        [Fact]
        public void Defaults_Are_Empty_Strings()
        {
            var options = new AzureVaultOptions();

            Assert.Equal(string.Empty, options.BaseUrl);
            Assert.Equal(string.Empty, options.ClientId);
            Assert.Equal(string.Empty, options.ClientSecret);
        }

        [Fact]
        public void Format_Contains_Only_BaseUrl_And_Not_Secrets()
        {
            var options = new AzureVaultOptions { BaseUrl = "https://kv.vault.azure.net/", ClientSecret = "topsecret" };

            var text = options.Format();

            Assert.Contains("\"BaseUrl\": \"https://kv.vault.azure.net/\"", text);
            Assert.DoesNotContain("topsecret", text);
            Assert.DoesNotContain("ClientSecret", text);
        }

        [Theory]
        [InlineData("not-a-guid", false)]
        [InlineData("11111111-2222-3333-4444-555555555555", true)]
        [InlineData("{11111111-2222-3333-4444-555555555555}", true)]
        public void ClientId_Validation_Requires_Guid(string clientId, bool valid)
        {
            var options = new AzureVaultOptions { BaseUrl = "https://kv.vault.azure.net/", ClientId = clientId };

            var ok = Validator.TryValidateObject(options, new ValidationContext(options), new List<ValidationResult>(), true);

            Assert.Equal(valid, ok);
        }

        [Fact]
        public void BaseUrl_Validation_Rejects_Invalid_Url()
        {
            var options = new AzureVaultOptions { BaseUrl = "nonsense" };
            var results = new List<ValidationResult>();

            var ok = Validator.TryValidateObject(options, new ValidationContext(options), results, true);

            Assert.False(ok);
            Assert.Contains(results, r => System.Linq.Enumerable.Contains(r.MemberNames, nameof(AzureVaultOptions.BaseUrl)));
        }
    }
}
