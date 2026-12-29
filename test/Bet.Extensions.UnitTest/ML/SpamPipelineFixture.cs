using System;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.ML.DataLoaders.ModelLoaders;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Bet.Extensions.UnitTest.ML
{
    /// <summary>
    /// Trains the embedded spam model once (in memory, no network) and shares the provider across tests.
    /// </summary>
    public class SpamPipelineFixture : IAsyncLifetime
    {
        public const string ModelName = "SpamModel";

        public ServiceProvider Provider { get; private set; } = default!;

        public async ValueTask InitializeAsync()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSpamModelCreationService<InMemoryModelLoader>(ModelName);
            Provider = services.BuildServiceProvider();

            using var scope = Provider.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<Bet.Extensions.ML.ModelCreation.Services.IModelCreationService>();
            await service.BuildModelsAsync(CancellationToken.None);
        }

        public ValueTask DisposeAsync()
        {
            Provider?.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
