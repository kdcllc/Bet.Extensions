using System;
using System.Linq;

using Bet.Extensions.ML;
using Bet.Extensions.ML.Azure.ModelLoaders;
using Bet.Extensions.ML.Spam.Models;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.ML;

using Xunit;

namespace Bet.Extensions.UnitTest.Closer
{
    public class MLAzureRegistrationTests
    {
        [Fact]
        public void FromAzureBlob_Registers_Storage_Services_And_Returns_Same_Builder()
        {
            var services = new ServiceCollection();
            var builder = new ModelPredictionEngineBuilder<SpamInput, SpamPrediction>(services, "spam");
            var before = services.Count;

            var result = builder.FromAzureBlob("models");

            Assert.Same(builder, result);
            Assert.True(services.Count > before);
            Assert.Contains(services, d => d.ServiceType == typeof(AzureStorageModelLoader)
                || d.ImplementationType == typeof(AzureStorageModelLoader));
        }

        [Fact]
        public void FromAzureBlob_Invokes_ConfigureStorage_Lazily_Not_At_Registration()
        {
            var services = new ServiceCollection();
            var builder = new ModelPredictionEngineBuilder<SpamInput, SpamPrediction>(services, "spam");
            var invoked = false;

            builder.FromAzureBlob("models", configureStorage: _ => invoked = true);

            Assert.False(invoked);
        }

        [Fact]
        public void FromAzureStorage_Registers_MSModelLoader_And_Returns_Same_Builder()
        {
            var services = new ServiceCollection();
            var builder = new PredictionEnginePoolBuilder<SpamInput, SpamPrediction>(services);

            var result = builder.FromAzureStorage("spam", "models", "spam.zip", TimeSpan.FromMinutes(5));

            Assert.Same(builder, result);
            Assert.Single(services.Where(d => d.ServiceType == typeof(AzureStorageMSModelLoader)));
        }

        [Fact]
        public void FromAzureStorage_Called_Twice_Registers_Loader_Once()
        {
            var services = new ServiceCollection();
            var builder = new PredictionEnginePoolBuilder<SpamInput, SpamPrediction>(services);

            builder.FromAzureStorage("a", "models", "a.zip", TimeSpan.FromMinutes(5));
            builder.FromAzureStorage("b", "models", "b.zip", TimeSpan.FromMinutes(5));

            Assert.Single(services.Where(d => d.ServiceType == typeof(AzureStorageMSModelLoader)));
        }
    }
}
