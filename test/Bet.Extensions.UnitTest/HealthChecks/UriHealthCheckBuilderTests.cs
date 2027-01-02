#pragma warning disable SA1202 // helpers placed next to the tests that use them

using System;

using Bet.Extensions.HealthChecks.UriCheck;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    public class UriHealthCheckBuilderTests
    {
        [Fact]
        public void Null_Arguments_Throw()
        {
            var b = new UriHealthCheckBuilder(new ServiceCollection(), "n");

            Assert.Throws<ArgumentNullException>(() => b.Add((Action<UriOptionsSetup>)null!));
            Assert.Throws<ArgumentNullException>(() => b.Add((UriOptionsSetup)null!));
        }

        [Fact]
        public void Add_Registers_Named_Options()
        {
            var services = new ServiceCollection();
            var b = new UriHealthCheckBuilder(services, "n");
            Assert.Equal("n", b.CheckName);
            Assert.Same(services, b.Services);

            b.Add(o => o.AddUri("http://localhost/a")).Add(new UriOptionsSetup(new Uri("http://localhost/b")));
            using var sp = services.BuildServiceProvider();

            var opts = sp.GetRequiredService<IOptionsMonitor<UriHealthCheckOptions>>().Get("n");
            Assert.Equal(2, opts.UriOptions.Count);
            Assert.Empty(sp.GetRequiredService<IOptionsMonitor<UriHealthCheckOptions>>().Get("other").UriOptions);
        }
    }
}
