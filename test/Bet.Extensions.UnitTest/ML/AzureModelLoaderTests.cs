using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;
using Bet.Extensions.ML;
using Bet.Extensions.ML.Azure.ModelLoaders;
using Bet.Extensions.ML.Azure.SourceLoaders;
using Bet.Extensions.ML.DataLoaders.ModelLoaders;
using Bet.Extensions.ML.DataLoaders.SourceLoaders;
using Bet.Extensions.ML.Spam.Models;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.ML;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.ML
{
    public class AzureModelLoaderTests
    {
        private static readonly ModelLoderFileOptions Opts = new ModelLoderFileOptions
        {
            ModelName = "spam",
            ModelFileName = "spam.zip",
            ModelResultFileName = "spam.json"
        };

        [Fact]
        public async Task SaveResultAsync_Complex_RoundTrips_Through_Loader()
        {
            var result = await SaveThenLoadResultAsync(new EvaluationResult { Name = "spam", Accuracy = 0.9 });

            Assert.Equal("spam", result.Name);
            Assert.Equal(0.9, result.Accuracy);
        }

        [Fact]
        public async Task LoadAsync_ReturnsBlobStream()
        {
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            using var expected = new MemoryStream(new byte[] { 1, 2, 3 });
            blob.Setup(b => b.GetAsync("spam", "spam.zip", It.IsAny<CancellationToken>())).ReturnsAsync(expected);
            using var loader = new AzureStorageModelLoader(blob.Object, NullLogger<AzureStorageModelLoader>.Instance);
            loader.Setup(Opts);

            var stream = await loader.LoadAsync(CancellationToken.None);

            Assert.Same(expected, stream);
            Assert.NotNull(loader.GetReloadToken());
        }

        [Fact]
        public async Task LoadAsync_MissingBlob_ThrowsApplicationException()
        {
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            blob.Setup(b => b.GetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((Stream?)null);
            using var loader = new AzureStorageModelLoader(blob.Object, NullLogger<AzureStorageModelLoader>.Instance);
            loader.Setup(Opts);

            var ex = await Assert.ThrowsAsync<ApplicationException>(() => loader.LoadAsync(CancellationToken.None));

            Assert.Equal("No Model was retrieved", ex.Message);
        }

        [Fact]
        public async Task SaveAsync_UploadsZipWithModelFileName()
        {
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            using var stream = new MemoryStream(new byte[] { 9 });
            using var loader = new AzureStorageModelLoader(blob.Object, NullLogger<AzureStorageModelLoader>.Instance);
            loader.Setup(Opts);

            await loader.SaveAsync(stream, CancellationToken.None);

            blob.Verify(b => b.AddAsync("spam", stream, "spam.zip", "application/zip", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task SaveResultAsync_UploadsJsonResultBlob()
        {
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            var result = new { Accuracy = 0.9 };
            using var loader = new AzureStorageModelLoader(blob.Object, NullLogger<AzureStorageModelLoader>.Instance);
            loader.Setup(Opts);

            await loader.SaveResultAsync(result, CancellationToken.None);

            blob.Verify(
                b => b.AddAsync(
                    "spam",
                    It.Is<byte[]>(x => Encoding.UTF8.GetString(x) == "{\"Accuracy\":0.9}"),
                    "spam.json",
                    "application/json",
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task SaveResultAsync_Enum_RoundTrips_Through_Loader()
        {
            Assert.Equal(DayOfWeek.Friday, await SaveThenLoadResultAsync(DayOfWeek.Friday));
        }

        [Fact]
        public async Task SaveResultAsync_String_RoundTrips_Through_Loader()
        {
            Assert.Equal("say \"hi\"", await SaveThenLoadResultAsync("say \"hi\""));
        }

        [Fact]
        public async Task LoadeResultAsync_DeserializesBlobJson()
        {
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            blob.Setup(b => b.GetAsync("spam", "spam.json", It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes("{\"Value\":42}")));
            using var loader = new AzureStorageModelLoader(blob.Object, NullLogger<AzureStorageModelLoader>.Instance);
            loader.Setup(Opts);

            var result = await loader.LoadeResultAsync<System.Collections.Generic.Dictionary<string, int>>(CancellationToken.None);

            Assert.Equal(42, result["Value"]);
        }

        [Fact]
        public void Constructor_NullArguments_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new AzureStorageModelLoader(new Mock<IStorageBlob<StorageBlobOptions>>().Object, null!));
            Assert.Throws<ArgumentNullException>(() => new AzureStorageModelLoader(null!, NullLogger<AzureStorageModelLoader>.Instance));
        }

        [Fact]
        public void Setup_WithWatching_ChecksBlobEtagAndKeepsModelLoaderUsable()
        {
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            blob.Setup(b => b.GetBlobAsync("spam", "spam.zip", It.IsAny<CancellationToken>()))
                .ReturnsAsync((Azure.Storage.Blobs.BlobClient?)null);
            using var loader = new AzureStorageModelLoader(blob.Object, NullLogger<AzureStorageModelLoader>.Instance);

            loader.Setup(new ModelLoderFileOptions
            {
                ModelName = "spam",
                ModelFileName = "spam.zip",
                WatchForChanges = true,
                ReloadInterval = TimeSpan.FromMinutes(10)
            });

            blob.Verify(b => b.GetBlobAsync("spam", "spam.zip", It.IsAny<CancellationToken>()), Times.Once);
            Assert.NotNull(loader.GetReloadToken());
        }

        [Fact]
        public void AzureStorageSourceLoader_LoadsRecordsFromMockedBlob()
        {
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            blob.Setup(b => b.GetAsync("spamModel", "data.tsv", It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes("ham\thello there\nspam\twin free prize\n")));
            blob.Setup(b => b.GetAsync("spamModel", "missing.tsv", It.IsAny<CancellationToken>()))
                .ReturnsAsync((Stream?)null);

            var services = new ServiceCollection();
            services.AddSingleton(blob.Object);
            services.AddSourceLoader<SpamInput, AzureStorageSourceLoader<SpamInput>>("spamModel", o =>
            {
                o.Sources.Add(new SourceLoaderFile<SpamInput> { FileName = "data.tsv", Delimiter = "\t", HasHeaderRecord = false });
                o.Sources.Add(new SourceLoaderFile<SpamInput> { FileName = "missing.tsv", Delimiter = "\t" });
            });
            using var sp = services.BuildServiceProvider();

            var loader = sp.GetRequiredService<IOptionsFactory<SourceLoaderOptions<SpamInput>>>().Create("spamModel").SourceLoader;
            var records = loader.LoadData().ToList();

            Assert.Equal(2, records.Count);
            Assert.Equal("spam", records[1].Label);
            Assert.Equal("win free prize", records[1].Message);
        }

        [Fact]
        public void AzureStorageSourceLoader_ZipFile_LoadsRecords()
        {
            var zip = File.ReadAllBytes("ML/DataSets/SpamModel-Source.zip");
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            blob.Setup(b => b.GetAsync("m", "SpamModel-Source.zip", It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new MemoryStream(zip));
            var services = new ServiceCollection();
            services.AddSingleton(blob.Object);
            services.AddSourceLoader<SpamInput, AzureStorageSourceLoader<SpamInput>>("m", o =>
                o.Sources.Add(new SourceLoaderFile<SpamInput> { FileName = "SpamModel-Source.zip", Delimiter = "," }));
            using var sp = services.BuildServiceProvider();

            var loader = sp.GetRequiredService<IOptionsFactory<SourceLoaderOptions<SpamInput>>>().Create("m").SourceLoader;

            Assert.NotEmpty(loader.LoadData());
        }

        [Fact]
        public void MSModelLoader_BeforeStart_ThrowsInvalidOperation()
        {
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            blob.Setup(b => b.GetBlobAsync("spam", "spam.zip", It.IsAny<CancellationToken>()))
                .ReturnsAsync((Azure.Storage.Blobs.BlobClient?)null);
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(blob.Object);
            services.AddSingleton<IOptions<MLOptions>>(Microsoft.Extensions.Options.Options.Create(new MLOptions()));
            services.AddTransient<AzureStorageMSModelLoader>();
            using var sp = services.BuildServiceProvider();

            var loader = sp.GetRequiredService<AzureStorageMSModelLoader>();

            Assert.Throws<InvalidOperationException>(() => loader.GetModel());
            Assert.Throws<InvalidOperationException>(() => loader.GetReloadToken());
            loader.Dispose();
        }

        private static async Task<T> SaveThenLoadResultAsync<T>(T value)
        {
            var stored = default(byte[]);
            var blob = new Mock<IStorageBlob<StorageBlobOptions>>();
            blob.Setup(b => b.AddAsync("spam", It.IsAny<byte[]>(), "spam.json", "application/json", It.IsAny<CancellationToken>()))
                .Callback<string, byte[], string, string, CancellationToken>((_, bytes, __, ___, ____) => stored = bytes)
                .ReturnsAsync("spam.json");
            blob.Setup(b => b.GetAsync("spam", "spam.json", It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new MemoryStream(stored!));
            using var loader = new AzureStorageModelLoader(blob.Object, NullLogger<AzureStorageModelLoader>.Instance);
            loader.Setup(Opts);

            await loader.SaveResultAsync(value, CancellationToken.None);
            Assert.NotNull(stored);

            return await loader.LoadeResultAsync<T>(CancellationToken.None);
        }

        private sealed class EvaluationResult
        {
            public string Name { get; set; } = string.Empty;

            public double Accuracy { get; set; }
        }
    }
}
