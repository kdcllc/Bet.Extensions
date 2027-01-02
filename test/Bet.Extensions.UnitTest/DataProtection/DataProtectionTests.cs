using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

using Bet.Extensions.DataProtection.AzureStorage;

using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.DataProtection
{
    public class DataProtectionTests
    {
        [Fact]
        public void Options_Should_Default_To_Empty_And_Require_Mandatory_Fields()
        {
            var o = new DataProtectionAzureStorageOptions();
            var results = new List<ValidationResult>();

            var valid = Validator.TryValidateObject(o, new ValidationContext(o), results, true);

            Assert.False(valid);
            var members = results.SelectMany(r => r.MemberNames).ToList();
            Assert.Contains(nameof(o.KeyVaultKeyId), members);
            Assert.Contains(nameof(o.Name), members);
            Assert.Contains(nameof(o.ContainerName), members);
            Assert.Contains(nameof(o.KeyBlobName), members);
            Assert.Equal(string.Empty, o.ConnectionString);
            Assert.Equal(string.Empty, o.Token);
        }

        [Fact]
        public void Options_Should_Be_Valid_With_Required_Fields_And_Url()
        {
            var o = new DataProtectionAzureStorageOptions
            {
                KeyVaultKeyId = "https://vault.example.invalid/keys/k",
                Name = "acct",
                ContainerName = "c",
                KeyBlobName = "b",
            };

            Assert.True(Validator.TryValidateObject(o, new ValidationContext(o), new List<ValidationResult>(), true));
        }

        [Fact]
        public void Disabled_Flag_Should_Not_Register_Anything()
        {
            var services = new ServiceCollection();

            var result = services.AddDataProtectionAzureStorage(Config(new () { ["AzureDataProtection"] = "false" }));

            Assert.Same(services, result);
            Assert.Empty(services);
        }

        [Fact]
        public void Missing_Flag_Should_Not_Register_Anything()
        {
            var services = new ServiceCollection();

            services.AddDataProtectionAzureStorage(Config(new ()));

            Assert.Empty(services);
        }

        [Fact]
        public void Enabled_Should_Register_KeyManagement_Setup_And_Bind_Options()
        {
            var config = Config(new ()
            {
                ["AzureDataProtection"] = "true",
                ["DataProtectionAzureStorage:KeyVaultKeyId"] = "https://vault.example.invalid/keys/k",
                ["DataProtectionAzureStorage:Name"] = "acct",
                ["DataProtectionAzureStorage:ContainerName"] = "cont",
                ["DataProtectionAzureStorage:KeyBlobName"] = "blob.xml",
            });
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(config);

            services.AddDataProtectionAzureStorage(config, setup: o => o.Token = "sas");

            using var sp = services.BuildServiceProvider();
            var opts = sp.GetRequiredService<IOptions<DataProtectionAzureStorageOptions>>().Value;
            Assert.Equal("acct", opts.Name);
            Assert.Equal("cont", opts.ContainerName);
            Assert.Equal("blob.xml", opts.KeyBlobName);
            Assert.Equal("sas", opts.Token);
            Assert.Contains(services, d => d.ServiceType == typeof(IPostConfigureOptions<KeyManagementOptions>)
                && d.ImplementationType == typeof(KeyManagementOptionsSetup));
            Assert.Same(opts, sp.GetRequiredService<DataProtectionAzureStorageOptions>());
        }

        [Fact]
        public void PostConfigure_Should_Throw_When_No_Credentials_Configured()
        {
            var options = Microsoft.Extensions.Options.Options.Create(new DataProtectionAzureStorageOptions { ContainerName = "c", KeyBlobName = "b" });
            var setup = new KeyManagementOptionsSetup(options, NullLogger<KeyManagementOptionsSetup>.Instance);

            var ex = Assert.Throws<ArgumentException>(() => setup.PostConfigure(null, new KeyManagementOptions()));

            Assert.StartsWith("One of the following must be set", ex.Message);
        }

        [Fact]
        public void Ctor_Should_Throw_On_Null_Logger()
        {
            var ex = Assert.Throws<ArgumentNullException>(
                () => new KeyManagementOptionsSetup(Microsoft.Extensions.Options.Options.Create(new DataProtectionAzureStorageOptions()), null!));

            Assert.Equal("logger", ex.ParamName);
        }

        [Fact]
        public void PostConfigure_Should_Throw_On_Unparseable_ConnectionString_Without_Name()
        {
            var options = Microsoft.Extensions.Options.Options.Create(new DataProtectionAzureStorageOptions { ConnectionString = "garbage" });
            var setup = new KeyManagementOptionsSetup(options, NullLogger<KeyManagementOptionsSetup>.Instance);

            Assert.Throws<ArgumentException>(() => setup.PostConfigure(null, new KeyManagementOptions()));
        }

        [Fact]
        public void Ctor_Should_Throw_On_Null_Options()
        {
            var ex = Assert.Throws<ArgumentNullException>(
                () => new KeyManagementOptionsSetup(null!, NullLogger<KeyManagementOptionsSetup>.Instance));

            Assert.Equal("dataProtectionOptions", ex.ParamName);
        }

        [Fact]
        public void ProtectKeysWithAzureKeyVault_Should_Throw_On_Null_Builder()
        {
            Assert.Throws<ArgumentNullException>(
                () => ((Microsoft.AspNetCore.DataProtection.IDataProtectionBuilder)null!).ProtectKeysWithAzureKeyVault());
        }

        [Fact]
        public void ProtectKeysWithAzureKeyVault_Should_Configure_XmlEncryptor()
        {
            var services = new ServiceCollection();
            var builder = services.AddDataProtection();
            services.Configure<DataProtectionAzureStorageOptions>(o => o.KeyVaultKeyId = "https://vault.example.invalid/keys/k/1");

            builder.ProtectKeysWithAzureKeyVault();

            using var sp = services.BuildServiceProvider();
            Assert.NotNull(sp.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlEncryptor);
        }

        [Fact]
        public void ProtectKeysWithAzureKeyVault_Should_Throw_On_Empty_KeyId()
        {
            var services = new ServiceCollection();
            var builder = services.AddDataProtection();
            services.Configure<DataProtectionAzureStorageOptions>(o => { });

            Assert.Throws<InvalidOperationException>(() => builder.ProtectKeysWithAzureKeyVault());
        }

        [Fact]
        public void PostConfigure_Should_Set_XmlRepository_Offline()
        {
            var handler = new Closer.DataProtectionStorageAccountTests.StubHandler();
            var o = new DataProtectionAzureStorageOptions { Name = "acct", Token = "sv=1&sig=a", ContainerName = "c", KeyBlobName = "b" };
            typeof(DataProtectionAzureStorageOptions).GetProperty("ClientOptions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance) !
                .SetValue(o, Closer.DataProtectionStorageAccountTests.Options(handler));
            var setup = new KeyManagementOptionsSetup(Microsoft.Extensions.Options.Options.Create(o), NullLogger<KeyManagementOptionsSetup>.Instance);
            var kmo = new KeyManagementOptions();

            setup.PostConfigure(null, kmo);

            Assert.NotNull(kmo.XmlRepository);
            Assert.Contains(handler.Requests, r => r.Method == System.Net.Http.HttpMethod.Put);
        }

        private static IConfiguration Config(Dictionary<string, string> values)
            => new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
