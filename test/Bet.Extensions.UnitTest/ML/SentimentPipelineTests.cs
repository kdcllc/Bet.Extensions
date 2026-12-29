using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.ML.DataLoaders;
using Bet.Extensions.ML.DataLoaders.ModelLoaders;
using Bet.Extensions.ML.ModelCreation;
using Bet.Extensions.ML.ModelCreation.Results;
using Bet.Extensions.ML.ModelCreation.Services;
using Bet.Extensions.ML.Prediction;
using Bet.Extensions.ML.Sentiment.Models;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Bet.Extensions.UnitTest.ML
{
    public class SentimentPipelineTests
    {
        [Fact]
        public void AddSentimentModelCreationService_RegistersDefinitionBuilderForModel()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSentimentModelCreationService<InMemoryModelLoader>("MySentiment", 0.2);

            using var sp = services.BuildServiceProvider();

            var builder = Assert.Single(sp.GetServices<IModelDefinitionBuilder<SentimentIssue, BinaryClassificationMetricsResult>>());
            Assert.Equal("MySentiment", builder.ModelName);
            Assert.NotNull(sp.GetService<IModelCreationService>());
        }

        [Fact]
        public async Task SentimentModel_TrainsSavesAndPredicts()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSentimentModelCreationService<InMemoryModelLoader>("SentimentModel", 0.2);
            services.AddModelPredictionEngine<SentimentIssue, SentimentPrediction>("SentimentModel")
                    .From<SentimentIssue, SentimentPrediction, InMemoryModelLoader>();

            using var sp = services.BuildServiceProvider();
            using (var scope = sp.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<IModelCreationService>().BuildModelsAsync(CancellationToken.None);
            }

            var storage = sp.GetRequiredService<InMemoryStorage>();
            var saved = await storage.LoadAsync("SentimentModel.zip", CancellationToken.None);
            Assert.True(saved.Length > 0);

            var engine = sp.GetRequiredService<IModelPredictionEngine<SentimentIssue, SentimentPrediction>>();
            var toxic = engine.Predict("SentimentModel", new SentimentIssue { Text = "You are a stupid idiot and I hate you, shut up" });
            var polite = engine.Predict("SentimentModel", new SentimentIssue { Text = "Thank you for the helpful article, great work and sources" });

            Assert.True(toxic.Probability > polite.Probability);
            Assert.True(toxic.Prediction);
            Assert.False(polite.Prediction);
        }
    }
}
