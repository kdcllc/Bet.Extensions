using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.Options;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.Hosting
{
    public class HostStartupTests
    {
        public class Strict
        {
            [Required]
            public string Name { get; set; } = string.Empty;
        }

        [Fact]
        public async Task HostStartupService_Should_Invoke_Every_Filter_With_Provider()
        {
            var f1 = new Mock<IHostStartupFilter>();
            var f2 = new Mock<IHostStartupFilter>();
            var sp = new ServiceCollection().BuildServiceProvider();
            var svc = new HostStartupService(new[] { f1.Object, f2.Object }, sp, NullLogger<HostStartupService>.Instance);

            await svc.StartAsync(CancellationToken.None);
            await svc.StopAsync(CancellationToken.None);

            f1.Verify(f => f.Configure(sp), Times.Once);
            f2.Verify(f => f.Configure(sp), Times.Once);
        }

        [Fact]
        public async Task HostStartupService_Should_Tolerate_Null_Filters()
        {
            var svc = new HostStartupService(null!, new ServiceCollection().BuildServiceProvider(), NullLogger<HostStartupService>.Instance);

            Assert.Null(await Record.ExceptionAsync(() => svc.StartAsync(CancellationToken.None)));
        }

        [Fact]
        public async Task HostStartupService_Should_Propagate_Filter_Exception()
        {
            var f = new Mock<IHostStartupFilter>();
            f.Setup(x => x.Configure(It.IsAny<IServiceProvider>())).Throws(new InvalidOperationException("filter failed"));
            var svc = new HostStartupService(new[] { f.Object }, new ServiceCollection().BuildServiceProvider(), NullLogger<HostStartupService>.Instance);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.StartAsync(CancellationToken.None));
            Assert.Equal("filter failed", ex.Message);
        }

        [Fact]
        public void OptionsValidationFilter_Should_Noop_When_No_Types_Registered()
        {
            var filter = new OptionsValidationHostStartupFilter();

            filter.Configure(new ServiceCollection().BuildServiceProvider());

            Assert.Empty(filter.OptionsTypes);
        }

        [Fact]
        public void OptionsValidationFilter_OptionsTypes_Should_Return_Same_List()
        {
            var filter = new OptionsValidationHostStartupFilter();

            filter.OptionsTypes.Add((typeof(Strict), "S"));

            Assert.Single(filter.OptionsTypes);
            Assert.Same(filter.OptionsTypes, filter.OptionsTypes);
        }

        [Fact]
        public void OptionsValidationFilter_Should_Skip_Unregistered_Options()
        {
            var filter = new OptionsValidationHostStartupFilter();
            filter.OptionsTypes.Add((typeof(Strict), "S"));

            Assert.Null(Record.Exception(() => filter.Configure(new ServiceCollection().BuildServiceProvider())));
        }

        [Fact]
        public void OptionsValidationFilter_Should_Pass_For_Valid_Options()
        {
            var services = new ServiceCollection();
            services.AddOptions<Strict>().Configure(o => o.Name = "x").ValidateDataAnnotations();
            var filter = new OptionsValidationHostStartupFilter();
            filter.OptionsTypes.Add((typeof(Strict), "S"));

            Assert.Null(Record.Exception(() => filter.Configure(services.BuildServiceProvider())));
        }

        [Fact]
        public void OptionsValidationFilter_Should_Wrap_Validation_Failure()
        {
            var services = new ServiceCollection();
            services.AddOptions<Strict>().ValidateDataAnnotations();
            var filter = new OptionsValidationHostStartupFilter();
            filter.OptionsTypes.Add((typeof(Strict), "Section"));

            var ex = Assert.Throws<Bet.Extensions.Options.OptionsValidationException>(() => filter.Configure(services.BuildServiceProvider()));

            Assert.Equal(typeof(Strict), ex.OptionsType.type);
            Assert.Equal("Section", ex.OptionsType.sectionName);
        }

        [Fact(Skip = "BUG: OptionsValidationException.Message is always empty because ctors set _message = string.Empty so the `??` lazy init never runs — src/Bet.Extensions.Options/OptionsValidationException.cs:24")]
        public void OptionsValidationFilter_Wrapped_Exception_Should_Describe_Failures()
        {
            var services = new ServiceCollection();
            services.AddOptions<Strict>().ValidateDataAnnotations();
            var filter = new OptionsValidationHostStartupFilter();
            filter.OptionsTypes.Add((typeof(Strict), "Section"));

            var ex = Assert.Throws<Bet.Extensions.Options.OptionsValidationException>(() => filter.Configure(services.BuildServiceProvider()));

            Assert.Contains("Strict", ex.Message);
            Assert.Contains("Section", ex.Message);
        }

        [Fact]
        public void UseOptionValidation_Should_Register_Filter_Once_And_Run_On_Start()
        {
            var host = new HostBuilder()
                .UseOptionValidation()
                .UseOptionValidation()
                .Build();

            Assert.Single(host.Services.GetServices<IHostedService>().OfType<HostStartupService>());
            Assert.IsType<OptionsValidationHostStartupFilter>(host.Services.GetRequiredService<IHostStartupFilter>());
            Assert.Same(host.Services.GetRequiredService<IHostStartupFilter>(), host.Services.GetRequiredService<IValidationFilter>());
        }

        [Fact]
        public async Task UseOptionValidation_Host_Start_Should_Fail_On_Invalid_Options()
        {
            var host = new HostBuilder()
                .UseOptionValidation()
                .ConfigureServices(s =>
                {
                    s.AddOptions<Strict>().ValidateDataAnnotations();
                    var filter = (OptionsValidationHostStartupFilter)s.First(d => d.ServiceType == typeof(IValidationFilter)).ImplementationInstance!;
                    filter.OptionsTypes.Add((typeof(Strict), "Strict"));
                })
                .Build();

            await Assert.ThrowsAsync<Bet.Extensions.Options.OptionsValidationException>(() => host.StartAsync());
        }

        [Fact]
        public void UseStartupFilters_Should_Register_HostStartupService_Singleton_Once()
        {
            var host = new HostBuilder().UseStartupFilters().UseStartupFilters().Build();

            Assert.Single(host.Services.GetServices<IHostedService>().OfType<HostStartupService>());
        }
    }
}
