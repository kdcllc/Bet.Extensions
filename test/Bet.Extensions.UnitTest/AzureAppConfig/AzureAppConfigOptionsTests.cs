using System;
using System.Collections.Generic;

using Bet.Extensions.AzureAppConfiguration;
using Bet.Extensions.AzureAppConfiguration.Options;

using Microsoft.Extensions.Configuration;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureAppConfig
{
    public class AzureAppConfigOptionsTests
    {
        [Fact]
        public void Sections_AzureAppConfig_Is_Stable()
        {
            Assert.Equal("AzureAppConfig", Sections.AzureAppConfig);
        }

        [Fact]
        public void Connect_Options_Have_Expected_Defaults()
        {
            var options = new AzureAppConfigConnectOptions();

            Assert.Null(options.ConnectionString);
            Assert.Null(options.Endpoint);
            Assert.Equal(5, options.MaxRetries);
        }

        [Fact]
        public void Filters_And_Worker_Options_Have_Expected_Defaults()
        {
            var filters = new FiltersOptions();
            var worker = new AzureAppConfigurationWorkerOptions();

            Assert.Empty(filters.Sections);
            Assert.Empty(filters.RefresSections);
            Assert.Equal(TimeSpan.FromSeconds(1), filters.CacheExpirationTime);
            Assert.Equal(TimeSpan.FromSeconds(30), worker.RefreshInterval);
        }

        [Fact]
        public void Options_Bind_From_Configuration()
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
            {
                { "AzureAppConfig:Endpoint", "https://x.azconfig.io" },
                { "AzureAppConfig:MaxRetries", "7" },
                { "AzureAppConfig:Filters:Sections:0", "App:*" },
                { "AzureAppConfig:Filters:CacheExpirationTime", "00:00:05" },
                { "AzureAppConfig:Worker:RefreshInterval", "00:01:00" },
            }).Build();

            var connect = new AzureAppConfigConnectOptions();
            config.Bind(Sections.AzureAppConfig, connect);
            var filters = new FiltersOptions();
            config.Bind($"{Sections.AzureAppConfig}:Filters", filters);
            var worker = new AzureAppConfigurationWorkerOptions();
            config.Bind($"{Sections.AzureAppConfig}:Worker", worker);

            Assert.Equal(new Uri("https://x.azconfig.io"), connect.Endpoint);
            Assert.Equal(7, connect.MaxRetries);
            Assert.Equal(new[] { "App:*" }, filters.Sections);
            Assert.Equal(TimeSpan.FromSeconds(5), filters.CacheExpirationTime);
            Assert.Equal(TimeSpan.FromMinutes(1), worker.RefreshInterval);
        }
    }
}
