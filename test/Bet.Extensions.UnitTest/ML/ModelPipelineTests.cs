using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.ML;
using Bet.Extensions.ML.DataLoaders;
using Bet.Extensions.ML.DataLoaders.ModelLoaders;
using Bet.Extensions.ML.DataLoaders.SourceLoaders;
using Bet.Extensions.ML.ModelCreation;
using Bet.Extensions.ML.ModelCreation.Results;
using Bet.Extensions.ML.Prediction;
using Bet.Extensions.ML.Spam.Models;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace Bet.Extensions.UnitTest.ML
{
    public class ModelPipelineTests : IClassFixture<SpamPipelineFixture>
    {
        private readonly SpamPipelineFixture _fixture;

        public ModelPipelineTests(SpamPipelineFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task ModelCreation_SavesModelAndMetricsResult()
        {
            var storage = _fixture.Provider.GetRequiredService<InMemoryStorage>();

            // the stream is intentionally not disposed: other tests share the in-memory model
            var model = await storage.LoadAsync("SpamModel.zip", CancellationToken.None);
            Assert.True(model.Length > 0);
        }

        [Fact]
        public async Task ModelCreation_SavedMetricsResult_CanBeLoaded()
        {
            var storage = _fixture.Provider.GetRequiredService<InMemoryStorage>();

            var result = await storage.LoadAsync<MulticlassClassificationFoldsAverageMetricsResult>("SpamModel.json", CancellationToken.None);

            Assert.NotNull(result);
            Assert.True(result.MicroAccuracyAverage > 0.5);
        }

        [Fact]
        public async Task ModelLoader_LoadeResultAsync_ReturnsSavedMetrics()
        {
            var loader = _fixture.Provider.GetRequiredService<IOptionsMonitor<ModelLoaderOptions>>()
                .Get(SpamPipelineFixture.ModelName).ModalLoader;

            var result = await loader.LoadeResultAsync<MulticlassClassificationFoldsAverageMetricsResult>(CancellationToken.None);

            Assert.NotNull(result);
            Assert.True(result.MicroAccuracyAverage > 0.5);
        }

        [Fact]
        public async Task InMemoryStorage_LoadAsync_CalledTwice_ReturnsEqualResults()
        {
            var storage = new InMemoryStorage();
            await storage.SaveAsync("{\"Score\":0.75}", "m.json", CancellationToken.None);

            var first = await storage.LoadAsync<Dictionary<string, double>>("m.json", CancellationToken.None);
            var second = await storage.LoadAsync<Dictionary<string, double>>("m.json", CancellationToken.None);

            Assert.Equal(0.75, first["Score"]);
            Assert.Equal(first, second);
        }

        [Fact]
        public void PredictionEngine_NamedModel_ClassifiesSpamAndHam()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(_fixture.Provider.GetRequiredService<InMemoryStorage>());
            services.AddModelPredictionEngine<SpamInput, SpamPrediction>(SpamPipelineFixture.ModelName)
                    .From<SpamInput, SpamPrediction, InMemoryModelLoader>();

            using var sp = services.BuildServiceProvider();
            var engine = sp.GetRequiredService<IModelPredictionEngine<SpamInput, SpamPrediction>>();

            var spam = engine.Predict(SpamPipelineFixture.ModelName, new SpamInput { Message = "free medicine winner! congratulations, you win free entry vouchers" });
            var ham = engine.Predict(SpamPipelineFixture.ModelName, new SpamInput { Message = "Yes we should meet over the weekend!" });

            Assert.Equal("spam", spam.IsSpam);
            Assert.Equal("ham", ham.IsSpam);

            var batch = engine.Predict(
                SpamPipelineFixture.ModelName,
                new[] { new SpamInput { Message = "Yes we should meet over the weekend!" }, new SpamInput { Message = "you win pills and free entry vouchers" } }).ToList();
            Assert.Equal(2, batch.Count);
            Assert.Equal("ham", batch[0].IsSpam);
            Assert.Equal("spam", batch[1].IsSpam);

            Assert.NotNull(engine.GetModel(SpamPipelineFixture.ModelName));
            Assert.NotNull(engine.MLContext);
            Assert.Throws<NullReferenceException>(() => engine.GetModel());
            Assert.Throws<ArgumentException>(() => engine.GetPredictionEngine());
            Assert.Throws<ArgumentNullException>(() => engine.ReturnPredictionEngine(SpamPipelineFixture.ModelName, null!));
            ((IDisposable)engine).Dispose();
        }

        [Fact]
        public void AddModelCreationService_RegistersEngineAndService()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSpamModelCreationService<InMemoryModelLoader>("A");
            services.AddSpamModelCreationService<InMemoryModelLoader>("B");

            Assert.Single(services, d => d.ServiceType == typeof(IModelCreationEngine));
            Assert.Single(services, d => d.ServiceType == typeof(Bet.Extensions.ML.ModelCreation.Services.IModelCreationService));
            using var sp = services.BuildServiceProvider();
            var builders = sp.GetServices<IModelDefinitionBuilder<SpamInput, MulticlassClassificationFoldsAverageMetricsResult>>().ToList();
            Assert.Equal(2, builders.Count);
            Assert.Contains(builders, b => b.ModelName == "A");
            Assert.Contains(builders, b => b.ModelName == "B");
        }

        [Fact]
        public void ModelCreationServiceBuilder_InvalidArguments_Throw()
        {
            Assert.Throws<ArgumentException>(() => new ModelCreationServiceBuilder<SpamInput, MulticlassClassificationFoldsAverageMetricsResult>(new ServiceCollection(), string.Empty));
            Assert.Throws<ArgumentNullException>(() => new ModelCreationServiceBuilder<SpamInput, MulticlassClassificationFoldsAverageMetricsResult>(null!, "m"));
            var b = new ModelCreationServiceBuilder<SpamInput, MulticlassClassificationFoldsAverageMetricsResult>(new ServiceCollection(), "m");
            Assert.Equal("m", b.ModelName);
        }

        [Fact]
        public void SourceLoader_CustomActionAndEmbedded_LoadRecords()
        {
            var services = new ServiceCollection();
            services.AddSourceLoader<SpamInput, EmbeddedSourceLoader<SpamInput>>("m", o =>
            {
                o.Sources.Add(new SourceLoaderFile<SpamInput> { CustomAction = () => new[] { new SpamInput { Label = "ham", Message = "x" } } });
                o.Sources.Add(new SourceLoaderFile<SpamInput> { FileName = "Content.SMSSpamCollection.txt", Delimiter = "\t", HasHeaderRecord = false });
            });
            using var sp = services.BuildServiceProvider();

            var loader = sp.GetRequiredService<IOptionsFactory<SourceLoaderOptions<SpamInput>>>().Create("m").SourceLoader;
            var data = loader.LoadData().ToList();

            Assert.Equal("x", data[0].Message);
            Assert.Equal(5573, data.Count);
        }

        [Fact]
        public async Task ModelLoader_Setup_EnablesReloadToken()
        {
            var loader = new InMemoryModelLoader(new InMemoryStorage());
            Assert.Throws<InvalidOperationException>(() => loader.GetReloadToken());

            loader.Setup(new ModelLoderFileOptions { ModelName = "m", ModelFileName = "m.zip", ModelResultFileName = "m.json" });
            Assert.NotNull(loader.GetReloadToken());

            await loader.SaveResultAsync(new { A = 1 }, CancellationToken.None);
        }

        [Fact]
        public void EmbeddedResourceHelper_ReadsEmbeddedCsv()
        {
            var records = Bet.Extensions.ML.Helpers.EmbeddedResourceHelper.GetRecords<SpamInput>("Content.SpamDetectionData.csv", ",", true);
            Assert.NotEmpty(records);
            Assert.All(records.Take(20), r => Assert.False(string.IsNullOrEmpty(r.Label)));
        }
    }
}
