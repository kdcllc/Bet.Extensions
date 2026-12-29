using System;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace Bet.Extensions.UnitTest.Options
{
    public class ConfigureOptionsMissingConfigurationTests
    {
        public class Sample
        {
            public string? Value { get; set; }
        }

        [Fact]
        public void ConfigureOptions_Without_IConfiguration_Throws_On_Value_Resolution()
        {
            var services = new ServiceCollection();
            services.AddOptions();
            services.ConfigureOptions<Sample>("S", (c, s, o) => { });

            using var provider = services.BuildServiceProvider();

            Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IOptions<Sample>>().Value);
        }
    }
}
