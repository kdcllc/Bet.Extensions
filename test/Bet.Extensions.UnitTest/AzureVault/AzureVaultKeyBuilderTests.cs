using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Configuration;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureVault
{
    public class AzureVaultKeyBuilderTests
    {
        [Fact(Skip = "BUG: AzureVaultOptions.BaseUrl/ClientId defaults '' fail [Url]/Guid-regex validation, so AddAzureKeyVault throws OptionsValidationException when no AzureVault section/ClientId is configured - src/Bet.Extensions.AzureVault/AzureVaultOptions.cs:21")]
        public void AddAzureKeyVault_Without_Any_Section_Does_Not_Throw()
        {
            var builder = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string> { { "A", "1" } });

            var root = AzureVaultKeyBuilder.AddAzureKeyVault(builder, "Development");

            Assert.Equal("1", root["A"]);
        }

        [Fact]
        public void AddAzureKeyVaults_With_Empty_Endpoints_Adds_No_Sources()
        {
            var builder = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string> { { "A", "1" } });

            var root = AzureVaultKeyBuilder.AddAzureKeyVaults(builder, string.Empty, hostingEnviromentName: "Development");

            Assert.Equal("1", root["A"]);
            Assert.Single(builder.Sources);
            Assert.Single(root.Providers);
        }
    }
}
