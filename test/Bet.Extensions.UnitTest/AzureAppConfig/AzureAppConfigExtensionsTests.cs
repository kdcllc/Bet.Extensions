using System;
using System.Collections.Generic;
using System.Linq;

using Bet.Extensions.AzureAppConfiguration;
using Bet.Extensions.AzureAppConfiguration.Options;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.AzureAppConfiguration.FeatureManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureAppConfig
{
    public class AzureAppConfigExtensionsTests
    {
        private static readonly Dictionary<string, string> Env = new Dictionary<string, string>
        {
            { "Environments:Development", "dev" },
        };

        [Fact]
        public void AddAzureAppConfiguration_Registers_A_Configuration_Source()
        {
            var builder = new ConfigurationBuilder().AddInMemoryCollection(Env);

            var result = builder.AddAzureAppConfiguration("Development", (c, f, ff) => { });

            Assert.Same(builder, result);
            Assert.Equal(2, builder.Sources.Count);
        }

        [Fact]
        public void Build_Without_Endpoint_Or_ConnectionString_Throws_And_Invokes_Callback_With_Bound_Options()
        {
            var dic = new Dictionary<string, string>(Env)
            {
                { "AzureAppConfig:MaxRetries", "7" },
                { "AzureAppConfig:Filters:Sections:0", "App:*" },
            };
            AzureAppConfigConnectOptions? seen = null;
            FiltersOptions? seenFilters = null;

            var builder = new ConfigurationBuilder()
                .AddInMemoryCollection(dic)
                .AddAzureAppConfiguration("Development", (c, f, ff) =>
                {
                    seen = c;
                    seenFilters = f;
                });

            Assert.ThrowsAny<Exception>(() => builder.Build());
            Assert.NotNull(seen);
            Assert.Equal(7, seen!.MaxRetries);
            Assert.Equal(new[] { "App:*" }, seenFilters!.Sections);
        }

        [Fact]
        public void UseAzureAppConfiguration_Returns_Same_Builder_And_Build_Without_Connection_Throws()
        {
            var builder = new HostBuilder();

            var result = builder.UseAzureAppConfiguration(configureWorker: (o, c) => o.RefreshInterval = null);

            Assert.Same(builder, result);
            Assert.ThrowsAny<Exception>(() => builder.Build());
        }
    }
}
