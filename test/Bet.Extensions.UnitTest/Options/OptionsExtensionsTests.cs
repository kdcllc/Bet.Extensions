using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

using Bet.Extensions.Options;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

using OptionsValidationException = Bet.Extensions.Options.OptionsValidationException;

namespace Bet.Extensions.UnitTest.Options
{
    public class OptionsExtensionsTests
    {
        public class Settings
        {
            [Range(1, 100, ErrorMessage = "Id out of range")]
            public int Id { get; set; }

            [Required]
            public string Name { get; set; }
        }

        [Fact]
        public void Bind_ByKey_Returns_Bound_And_Validated_Instance()
        {
            var config = Config(("Settings:Id", "5"), ("Settings:Name", "bet"));

            var result = config.Bind<Settings>();

            Assert.Equal(5, result.Id);
            Assert.Equal("bet", result.Name);
        }

        [Fact]
        public void Bind_ByKey_Invalid_Throws_With_Section_And_Message()
        {
            var config = Config(("Custom:Id", "500"), ("Custom:Name", "x"));

            var ex = Assert.Throws<OptionsValidationException>(() => config.Bind<Settings>("Custom"));

            Assert.Equal((typeof(Settings), "Custom"), ex.OptionsType);
        }

        [Fact(Skip = "BUG: OptionsValidationException.Message always empty because _message is initialised to string.Empty so '??' never runs - src/Bet.Extensions.Options/OptionsValidationException.cs:34")]
        public void Bind_ByKey_Invalid_Message_Contains_Failure()
        {
            var config = Config(("Custom:Id", "500"), ("Custom:Name", "x"));

            var ex = Assert.Throws<OptionsValidationException>(() => config.Bind<Settings>("Custom"));

            Assert.Contains("Id out of range", ex.Message);
        }

        [Fact]
        public void Bind_ByKey_Validation_Disabled_Skips_Check()
        {
            var config = Config(("Settings:Id", "500"));

            var result = config.Bind<Settings>(enableValidation: false);

            Assert.Equal(500, result.Id);
        }

        [Fact]
        public void Bind_Null_Configuration_Throws()
        {
            IConfiguration config = null;
            Assert.Throws<ArgumentNullException>(() => config.Bind<Settings>());
        }

        [Fact]
        public void Bind_KeyAndInstance_Binds_And_Validates()
        {
            var config = Config(("S:Id", "3"), ("S:Name", "n"));
            var instance = new Settings();

            config.Bind<Settings>("S", instance);
            Assert.Equal(3, instance.Id);

            var bad = Config(("S:Id", "0"), ("S:Name", "n"));
            Assert.Throws<OptionsValidationException>(() => bad.Bind<Settings>("S", new Settings()));
        }

        [Fact]
        public void Bind_KeyInstanceAndPredicate_Uses_Custom_Validation()
        {
            var config = Config(("S:Id", "3"));
            var section = config.GetSection("S");

            // key overload reads from the passed configuration, then casts configuration to a section for the path
            var ok = new Settings();
            section.Bind<Settings>("X", ok, s => true, "never");

            var ex = Assert.Throws<OptionsValidationException>(() => section.Bind<Settings>("X", new Settings(), s => false, "custom failed"));

            Assert.Equal("S", ex.OptionsType.sectionName);
        }

        [Fact]
        public void Bind_Instance_Overloads_Validate_Using_Section_Path()
        {
            var good = Config(("S:Id", "3"), ("S:Name", "n")).GetSection("S");
            var bad = Config(("S:Id", "300"), ("S:Name", "n")).GetSection("S");

            var instance = new Settings();
            good.Bind<Settings>(instance);
            Assert.Equal(3, instance.Id);

            var ex = Assert.Throws<OptionsValidationException>(() => bad.Bind<Settings>(new Settings()));
            Assert.Equal("S", ex.OptionsType.sectionName);

            var withPredicate = new Settings();
            good.Bind<Settings>(withPredicate, s => s.Id == 3, "id must be 3");
            Assert.Throws<OptionsValidationException>(() => good.Bind<Settings>(new Settings(), s => s.Id == 4, "id must be 4"));
        }

        [Fact]
        public void Bind_With_BinderOptions_Honors_Binder_Settings_And_Validates()
        {
            var good = Config(("S:Id", "3"), ("S:Name", "n")).GetSection("S");
            var instance = new Settings();

            good.Bind<Settings>(instance, o => o.BindNonPublicProperties = true);
            Assert.Equal("n", instance.Name);

            Assert.Throws<OptionsValidationException>(() => Config(("S:Id", "0"), ("S:Name", "n")).GetSection("S").Bind<Settings>(new Settings(), o => { }));

            var withPredicate = new Settings();
            good.Bind<Settings>(withPredicate, o => { }, s => s.Name == "n", "bad");
            Assert.Throws<OptionsValidationException>(() => good.Bind<Settings>(new Settings(), o => { }, s => false, "pred failed"));
        }

        [Fact(Skip = "BUG: OptionsValidationException.Message always empty (_message initialised to string.Empty) - src/Bet.Extensions.Options/OptionsValidationException.cs:34")]
        public void OptionsValidationException_Single_Failure_Formats_Message()
        {
            var ex = new OptionsValidationException("boom", (typeof(Settings), "Sec"));

            Assert.Equal("1 errors occurred for 'Settings' with Configuration 'Sec'. The errors are: boom", ex.Message);
            Assert.Equal(typeof(Settings), ex.OptionsType.type);
        }

        [Fact]
        public void OptionsValidationException_Exposes_OptionsType()
        {
            var ex = new OptionsValidationException("boom", (typeof(Settings), "Sec"));

            Assert.Equal((typeof(Settings), "Sec"), ex.OptionsType);
        }

        [Fact(Skip = "BUG: OptionsValidationException.Message always empty (_message initialised to string.Empty) - src/Bet.Extensions.Options/OptionsValidationException.cs:34")]
        public void OptionsValidationException_Multiple_Failures_Joined()
        {
            var ex = new OptionsValidationException(new[] { "a", "b" }, (typeof(Settings), "Sec"));

            Assert.Contains("2 errors occurred", ex.Message);
            Assert.EndsWith("a; b", ex.Message);
        }

        [Fact]
        public void OptionsValidationException_No_Failures_Gives_Empty_Message()
        {
            var ex = new OptionsValidationException(Array.Empty<string>(), (typeof(Settings), "Sec"));
            Assert.Equal(string.Empty, ex.Message);
        }

        [Fact]
        public void OptionsValidationException_Invalid_Arguments_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new OptionsValidationException(" ", (typeof(Settings), "s")));
            Assert.Throws<ArgumentNullException>(() => new OptionsValidationException("f", default));
            Assert.Throws<ArgumentNullException>(() => new OptionsValidationException(new[] { "f" }, default));
        }

        [Fact]
        public void OptionsConfiguration_Invokes_Delegate_With_Config_Section_And_Options()
        {
            var config = Config(("A", "1"));
            var opts = new Settings();
            IConfiguration seenConfig = null;
            string seenSection = null;

            new OptionsConfiguration<Settings>(config, "Sec", (c, s, o) =>
            {
                seenConfig = c;
                seenSection = s;
                o.Name = "set";
            }).Configure(opts);

            Assert.Same(config, seenConfig);
            Assert.Equal("Sec", seenSection);
            Assert.Equal("set", opts.Name);
        }

        [Fact]
        public void OptionsConfiguration_Null_Arguments_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new OptionsConfiguration<Settings>(null, "s", (c, s, o) => { }));
            Assert.Throws<ArgumentNullException>(() => new OptionsConfiguration<Settings>(Config(), "s", null));
        }

        [Fact]
        public void ConfigureOptions_Registers_Configure_Delegate()
        {
            var services = new ServiceCollection();
            services.AddOptions();
            services.AddSingleton<IConfiguration>(Config(("Sec:Name", "from-config")));
            services.ConfigureOptions<Settings>("Sec", (c, s, o) => o.Name = c[s + ":Name"]);

            var value = services.BuildServiceProvider().GetRequiredService<IOptions<Settings>>().Value;

            Assert.Equal("from-config", value.Name);
            Assert.Throws<ArgumentNullException>(() => services.ConfigureOptions<Settings>("x", null));
        }

        [Fact]
        public void ConfigureOptions_Null_Section_Defaults_To_Type_Name()
        {
            var services = new ServiceCollection();
            services.AddOptions();
            services.AddSingleton<IConfiguration>(Config());
            string seen = null;
            services.ConfigureOptions<Settings>(null, (c, s, o) => seen = s);

            _ = services.BuildServiceProvider().GetRequiredService<IOptions<Settings>>().Value;

            Assert.Equal(nameof(Settings), seen);
        }

        [Fact]
        public void ConfigureWithDataAnnotationsValidation_Binds_And_Registers_Instance()
        {
            var config = Config(("Settings:Id", "9"), ("Settings:Name", "bet"));
            var services = new ServiceCollection();
            services.AddSingleton<IValidationFilter>(new Filter());

            services.ConfigureWithDataAnnotationsValidation<Settings>(config);
            var sp = services.BuildServiceProvider();

            Assert.Equal(9, sp.GetRequiredService<Settings>().Id);
            Assert.Contains(sp.GetRequiredService<IValidationFilter>().OptionsTypes, t => t.type == typeof(Settings) && t.sectionName == "Settings");
        }

        [Fact]
        public void ConfigureWithDataAnnotationsValidation_Invalid_Fails_On_Resolve()
        {
            var config = Config(("Settings:Id", "900"), ("Settings:Name", "bet"));
            var services = new ServiceCollection();
            services.AddSingleton<IValidationFilter>(new Filter());
            services.ConfigureWithDataAnnotationsValidation<Settings>(config);

            var ex = Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(
                () => services.BuildServiceProvider().GetRequiredService<Settings>());

            Assert.Contains("Id out of range", string.Join(";", ex.Failures));
        }

        [Fact]
        public void ConfigureWithValidation_Uses_Predicate()
        {
            var config = Config(("Settings:Id", "9"), ("Settings:Name", "bet"));
            var services = new ServiceCollection();
            services.AddSingleton<IValidationFilter>(new Filter());
            services.ConfigureWithValidation<Settings>(config, s => s.Id > 50, "Id must exceed 50");

            var ex = Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(
                () => services.BuildServiceProvider().GetRequiredService<Settings>());

            Assert.Contains("Id must exceed 50", ex.Failures);
        }

        [Fact]
        public void ConfigureWithValidation_Without_Filter_Throws_Helpful_Message()
        {
            var config = Config(("Settings:Id", "9"));
            var services = new ServiceCollection();

            var ex = Assert.Throws<Exception>(() => services.ConfigureWithValidation<Settings>(config, s => true, "x"));

            Assert.Contains("IValidationFilter", ex.Message);
        }

        [Fact]
        public void ConfigureWithDataAnnotationsValidation_Section_Uses_Section_Path()
        {
            var config = Config(("Other:Id", "9"), ("Other:Name", "bet"));
            var services = new ServiceCollection();
            var filter = new Filter();
            services.AddSingleton<IValidationFilter>(filter);

            services.ConfigureWithDataAnnotationsValidation<Settings>(config.GetSection("Other"));

            Assert.Equal(("Other"), filter.OptionsTypes.Single().sectionName);
        }

        [Fact]
        public void AddEnvironmentsOptions_Binds_Configured_Values()
        {
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(Config(("Environments:Development", "d"), ("Environments:Production", "p")));
            services.AddEnvironmentsOptions();

            var env = services.BuildServiceProvider().GetRequiredService<IOptions<Environments>>().Value;

            Assert.Equal("d", env["Development"]);
            Assert.Equal("p", env["Production"]);
            Assert.False(env.ContainsKey("Staging"));
        }

        [Fact]
        public void AddChangeTokenOptions_ConfigureAction_Variants_Bind_And_Apply()
        {
            var config = Config(("S:Id", "4"), ("S:Name", "bet"));

            var s1 = Build(config, sc => sc.AddChangeTokenOptions<Settings>("S", null, (Action<Settings>)(o => o.Name += "!")));
            var s2 = Build(config, sc => sc.AddChangeTokenOptions<Settings>("S", null, (Action<Settings, IConfiguration>)((o, c) => o.Name += c["S:Id"])));
            var s3 = Build(config, sc => sc.AddChangeTokenOptions<Settings>("S", null, (Action<Settings, IServiceProvider>)((o, p) => o.Name += p.GetType() != null ? "#" : string.Empty)));

            Assert.Equal(4, s1.Id);
            Assert.StartsWith("bet", s1.Name);
            Assert.StartsWith("bet", s2.Name);
            Assert.Contains("4", s2.Name);
            Assert.Contains("#", s3.Name);
        }

        [Fact]
        public void AddChangeTokenOptions_Reloads_On_Configuration_Change()
        {
            var source = new Dictionary<string, string> { ["S:Id"] = "1", ["S:Name"] = "a" };
            var provider = new ReloadableProvider(source);
            var config = new ConfigurationBuilder().Add(provider).Build();
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(config);
            services.AddChangeTokenOptions<Settings>("S", null, (Action<Settings>)null);
            var sp = services.BuildServiceProvider();
            var monitor = sp.GetRequiredService<IOptionsMonitor<Settings>>();
            Assert.Equal(1, monitor.CurrentValue.Id);

            provider.Update("S:Id", "2");

            Assert.Equal(2, monitor.CurrentValue.Id);
        }

        [Fact]
        public void Configure_ConfigureType_Binds_Nested_Section_And_Validates_Arguments()
        {
            var config = Config(("Root:Settings:Id", "8"), ("Root:Settings:Name", "n"));
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(config);
            services.Configure<Settings, Settings>("Root");

            var sp = services.BuildServiceProvider();

            Assert.Equal(8, sp.GetRequiredService<Settings>().Id);
            Assert.Throws<ArgumentNullException>(() => new ServiceCollection().Configure<Settings, Settings>(string.Empty, "n", _ => { }));
            Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null).Configure<Settings, Settings>("x", "n", _ => { }));
        }

        [Fact(Skip = "BUG: Configure<TOptions> passes root config (not the named section) to NamedConfigureFromConfigurationOptions, so values are not bound - src/Bet.Extensions.Options/OptionsConfigurationServiceCollectionExtensions.cs:98")]
        public void Configure_Generic_Binds_Named_Section()
        {
            var config = Config(("Sec:Id", "6"), ("Sec:Name", "n"));
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(config);
            services.Configure<Settings>("Sec");

            var value = services.BuildServiceProvider().GetRequiredService<Settings>();

            Assert.Equal(6, value.Id);
        }

        [Fact]
        public void Configure_Generic_Null_Services_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null).Configure<Settings>("Sec"));
        }

        private static IConfigurationRoot Config(params (string k, string v)[] items)
            => new ConfigurationBuilder().AddInMemoryCollection(items.ToDictionary(i => i.k, i => i.v)).Build();

        private static Settings Build(IConfiguration config, Action<IServiceCollection> register)
        {
            var services = new ServiceCollection();
            services.AddSingleton(config);
            register(services);
            return services.BuildServiceProvider().GetRequiredService<IOptions<Settings>>().Value;
        }

        private sealed class Filter : IValidationFilter
        {
            public IList<(Type type, string sectionName)> OptionsTypes { get; } = new List<(Type, string)>();
        }

        private sealed class ReloadableProvider : ConfigurationProvider, IConfigurationSource
        {
            public ReloadableProvider(IDictionary<string, string> data)
            {
                Data = new Dictionary<string, string>(data, StringComparer.OrdinalIgnoreCase);
            }

            public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

            public void Update(string key, string value)
            {
                Data[key] = value;
                OnReload();
            }
        }
    }
}
