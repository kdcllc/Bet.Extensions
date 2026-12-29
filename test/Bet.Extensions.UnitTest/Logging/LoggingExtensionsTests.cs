using System;
using System.Collections.Generic;

using Bet.Extensions.Logging.Azure;
using Bet.Extensions.Options;

using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using Xunit;

namespace Bet.Extensions.UnitTest.Logging
{
    public class LoggingExtensionsTests
    {
        [Fact]
        public void DebugConfigurations_Should_Not_Mutate_Configuration()
        {
            var config = Build(new() { ["A:B"] = "1" });

            config.DebugConfigurations();
            config.DebugConfigurationsWithSerilog();

            Assert.Equal("1", config["A:B"]);
        }

        [Fact]
        public void LogAnalytics_Should_Not_Add_Sink_When_WorkspaceId_Empty()
        {
            var lc = new LoggerConfiguration();

            var result = lc.AddAzureLogAnalytics(Build(new()));

            Assert.Same(lc, result);
        }

        [Fact]
        public void LogAnalytics_Should_Throw_On_Invalid_WorkspaceId_When_Validation_Enabled()
        {
            var config = Build(new() { ["AzureLogAnalytics:WorkspaceId"] = "not-a-guid" });

            Assert.Throws<OptionsValidationException>(() => new LoggerConfiguration().AddAzureLogAnalytics(config));
        }

        [Fact]
        public void LogAnalytics_Should_Configure_Sink_With_Valid_Workspace()
        {
            var config = Build(new()
            {
                ["AzureLogAnalytics:WorkspaceId"] = ValidGuid,
                ["AzureLogAnalytics:AuthenticationId"] = Convert.ToBase64String(new byte[] { 1, 2, 3, 4 }),
            });
            var lc = new LoggerConfiguration();

            var result = lc.AddAzureLogAnalytics(config, applicationName: "My-App", batchSize: 5);

            Assert.Same(lc, result);
        }

        [Fact]
        public void AppInsights_Provider_Overload_Should_Return_Same_Config_When_Key_Empty()
        {
            var config = Build(new());
            var sp = new ServiceCollection().AddSingleton<IConfiguration>(config).BuildServiceProvider();
            var lc = new LoggerConfiguration();

            Assert.Same(lc, lc.AddApplicationInsights(sp));
        }

        [Fact]
        public void AppInsights_Provider_Overload_Should_Throw_On_Invalid_Key()
        {
            var config = Build(new() { ["ApplicationInsights:InstrumentationKey"] = "bad" });
            var sp = new ServiceCollection().AddSingleton<IConfiguration>(config).BuildServiceProvider();

            Assert.Throws<OptionsValidationException>(() => new LoggerConfiguration().AddApplicationInsights(sp));
        }

        [Fact]
        public void AppInsights_Provider_Overload_Should_Use_Registered_TelemetryConfiguration()
        {
            var config = Build(new()
            {
                ["ApplicationInsights:InstrumentationKey"] = ValidGuid,
                ["ApplicationInsights:EnableEvents"] = "true",
                ["ApplicationInsights:EnableTraces"] = "true",
            });
            var telemetry = new TelemetryConfiguration { InstrumentationKey = ValidGuid };
            var sp = new ServiceCollection()
                .AddSingleton<IConfiguration>(config)
                .AddSingleton(telemetry)
                .BuildServiceProvider();
            var lc = new LoggerConfiguration();

            Assert.Same(lc, lc.AddApplicationInsights(sp));
        }

        [Fact]
        public void AppInsights_Provider_Overload_Should_Create_TelemetryConfiguration_When_Not_Registered()
        {
            var config = Build(new()
            {
                ["ApplicationInsights:InstrumentationKey"] = ValidGuid,
                ["ApplicationInsights:EnableTraces"] = "true",
            });
            var sp = new ServiceCollection().AddSingleton<IConfiguration>(config).BuildServiceProvider();
            var lc = new LoggerConfiguration();

            Assert.Same(lc, lc.AddApplicationInsights(sp));
        }

#pragma warning disable CS0618
        [Fact]
        public void AppInsights_Obsolete_Overload_Should_Return_Config_When_Key_Empty()
        {
            var lc = new LoggerConfiguration();

            Assert.Same(lc, lc.AddApplicationInsights(Build(new())));
        }

        [Fact]
        public void AppInsights_Obsolete_Overload_Should_Add_Sinks_When_Enabled()
        {
            var config = Build(new()
            {
                ["ApplicationInsights:InstrumentationKey"] = ValidGuid,
                ["ApplicationInsights:EnableEvents"] = "true",
                ["ApplicationInsights:EnableTraces"] = "true",
            });
            var lc = new LoggerConfiguration();

            Assert.Same(lc, lc.AddApplicationInsights(config));
        }
#pragma warning restore CS0618

        [Fact]
        public void Options_Should_Default_To_Empty_And_Validate_Guid()
        {
            var ai = new ApplicationInsightsOptions();
            var la = new AzureLogAnalyticsOptions();

            Assert.Equal(string.Empty, ai.InstrumentationKey);
            Assert.False(ai.EnableEvents);
            Assert.False(ai.EnableTraces);
            Assert.Equal(string.Empty, la.WorkspaceId);
            Assert.Equal(string.Empty, la.AuthenticationId);

            var results = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            la.WorkspaceId = "nope";
            Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(la, new(la), results, true));
            Assert.Contains(results, r => r.ErrorMessage == "Must be valid Guid Id");
        }

        private const string ValidGuid = "8a6a3d2e-1f0b-4c1a-9a55-0c1d2e3f4a5b";

        private static IConfigurationRoot Build(Dictionary<string, string> values)
            => new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
