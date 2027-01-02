using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class StorageBlobTests
    {
        private readonly Mock<BlobContainerClient> _container = StorageTestHelpers.Container();

        private readonly StorageBlob<StorageBlobOptions> _sut;

        public StorageBlobTests()
        {
            var options = new StorageBlobOptions { ContainerName = "models" };
            _sut = Create(options, new StorageAccountOptions());
            foreach (var key in new[] { string.Empty, "k" })
            {
                StorageTestHelpers.Inject<Lazy<Task<BlobContainerClient>>>(
                    _sut,
                    "_namedContainers",
                    key,
                    new Lazy<Task<BlobContainerClient>>(() => Task.FromResult(_container.Object)));
            }
        }

        [Fact]
        public void GetNamedContainer_Without_ContainerName_Throws()
        {
            var sut = Create(new StorageBlobOptions(), new StorageAccountOptions());

            var ex = Assert.Throws<ArgumentNullException>(() => sut.GetNamedContainer("x"));

            Assert.Contains("ContainerName", ex.Message);
        }

        [Fact]
        public async Task GetNamedContainer_Uses_Container_From_Sas_Uri_Without_Mutating_Options()
        {
            var requests = new List<Uri>();
            var handler = new StubHandler(requests);
            var account = new StorageAccountOptions
            {
                Token = "https://acct.blob.core.windows.net/certs?sv=2019&sig=abc",
                Transport = new Azure.Core.Pipeline.HttpClientTransport(new System.Net.Http.HttpClient(handler)),
            };
            new StorageAccountOptionsSetup(NullLogger<StorageAccountOptionsSetup>.Instance).PostConfigure(null, account);
            var blobOptions = new StorageBlobOptions();
            var sut = Create(blobOptions, account);

            var container = await sut.GetNamedContainer("n").Value;

            Assert.Equal("certs", container.Name);
            Assert.Equal(string.Empty, blobOptions.ContainerName);
            Assert.All(requests, r => Assert.Equal("/certs", r.AbsolutePath));
        }

        [Fact]
        public async Task GetNamedContainer_Without_Account_Throws_NullReference()
        {
            var sut = Create(new StorageBlobOptions { ContainerName = "c" }, new StorageAccountOptions());

            var lazy = sut.GetNamedContainer("x");

            await Assert.ThrowsAsync<NullReferenceException>(() => lazy.Value);
            Assert.Same(lazy, sut.GetNamedContainer("x"));
        }

        [Fact]
        public async Task GetNamedContainer_Creates_Container_With_PublicAccessType()
        {
            var clients = new Mock<StorageAccountClients>();
            clients.Setup(c => c.GetBlobContainerClient("pub")).Returns(_container.Object);
            _container.Setup(c => c.CreateIfNotExistsAsync(PublicAccessType.Blob, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(BlobsModelFactory.BlobContainerInfo(default, DateTimeOffset.UtcNow), 201));
            var sut = Create(
                new StorageBlobOptions { ContainerName = "pub", PublicAccessType = PublicAccessType.Blob },
                StorageTestHelpers.AccountOptions(clients));

            var container = await sut.GetNamedContainer("n").Value;

            Assert.Same(_container.Object, container);
            _container.Verify(c => c.CreateIfNotExistsAsync(PublicAccessType.Blob, null, null, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetAllAsync_Collects_Blobs_Across_Pages()
        {
            var b1 = BlobsModelFactory.BlobItem("a");
            var b2 = BlobsModelFactory.BlobItem("b");
            _container.Setup(c => c.GetBlobsAsync(BlobTraits.None, BlobStates.None, "pre", It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<BlobItem>(new[] { b1 }, new[] { b2 }));

            var result = (await _sut.GetAllAsync(string.Empty, "pre")).ToList();

            Assert.Equal(new[] { b1, b2 }, result);
        }

        [Fact]
        public async Task GetAllAsync_Default_Overload_Returns_Empty_For_Empty_Container()
        {
            _container.Setup(c => c.GetBlobsAsync(BlobTraits.None, BlobStates.None, string.Empty, It.IsAny<CancellationToken>()))
                .Returns(StorageTestHelpers.AsyncPages<BlobItem>(new BlobItem[0]));

            var result = await _sut.GetAllAsync();

            Assert.Empty(result);
        }

        [Fact]
        public async Task GetAsync_Returns_Null_When_Blob_Does_Not_Exist()
        {
            var blob = StorageTestHelpers.Blob("missing");
            blob.Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(StorageTestHelpers.Resp(false));
            _container.Setup(c => c.GetBlobClient("missing")).Returns(blob.Object);

            Assert.Null(await _sut.GetAsync("missing"));
            Assert.Null(await _sut.GetBytesAsync("missing"));
        }

        [Fact]
        public async Task GetAsync_Downloads_Content_Into_Rewound_Stream()
        {
            SetupBlobContent("doc", "hello");

            using var stream = await _sut.GetAsync("doc");

            Assert.Equal(0, stream!.Position);
            Assert.Equal("hello", new StreamReader(stream).ReadToEnd());
        }

        [Fact]
        public async Task GetBytesAsync_Returns_Content_Bytes()
        {
            SetupBlobContent("doc", "bytes");

            var bytes = await _sut.GetBytesAsync(string.Empty, "doc");

            Assert.Equal(Encoding.UTF8.GetBytes("bytes"), bytes);
        }

        [Fact]
        public async Task GetAsync_Swallows_Download_Exception_And_Returns_Empty_Stream()
        {
            var blob = StorageTestHelpers.Blob("bad");
            blob.Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(StorageTestHelpers.Resp(true));
            blob.Setup(b => b.DownloadToAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
            _container.Setup(c => c.GetBlobClient("bad")).Returns(blob.Object);

            using var stream = await _sut.GetAsync("bad");

            Assert.Equal(0, stream!.Length);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public async Task Methods_Require_BlobName(string? name)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => _sut.GetAsync(string.Empty, name!));
            await Assert.ThrowsAsync<ArgumentException>(() => _sut.GetBlobAsync(string.Empty, name!));
            await Assert.ThrowsAsync<ArgumentException>(() => _sut.DeleteAsync(string.Empty, name!));
            await Assert.ThrowsAsync<ArgumentException>(() => _sut.GetAsync<string>(string.Empty, name!));
        }

        [Fact]
        public async Task GetBlobAsync_Returns_Blob_Client()
        {
            var blob = StorageTestHelpers.Blob("ref").Object;
            _container.Setup(c => c.GetBlobClient("ref")).Returns(blob);

            Assert.Same(blob, await _sut.GetBlobAsync("ref"));
        }

        [Fact]
        public async Task GetAsync_Generic_Deserializes_Json()
        {
            SetupBlobContent("k", "{\"Name\":\"n\",\"Count\":3}");

            var result = await _sut.GetAsync<TestPayload>("k", "k");

            Assert.Equal("n", result.Name);
            Assert.Equal(3, result.Count);
        }

        [Fact]
        public async Task GetAsync_Generic_Converts_Simple_Types()
        {
            SetupBlobContent("k", "42");

            Assert.Equal(42, await _sut.GetAsync<int>("k", "k"));
        }

        [Fact]
        public async Task GetAsync_Generic_Returns_Default_For_Missing_Or_Empty_Blob()
        {
            var blob = StorageTestHelpers.Blob("k");
            blob.Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(StorageTestHelpers.Resp(false));
            _container.Setup(c => c.GetBlobClient("k")).Returns(blob.Object);

            Assert.Null(await _sut.GetAsync<TestPayload>("k", "k"));

            SetupBlobContent("k", string.Empty);

            Assert.Null(await _sut.GetAsync<TestPayload>("k", "k"));
        }

        [Fact]
        public async Task GetAsync_Generic_Default_Overload_Reads_Named_Blob()
        {
            SetupBlobContent("k", "{\"Name\":\"n\",\"Count\":3}");

            var result = await _sut.GetAsync<TestPayload>("k");

            Assert.Equal("n", result.Name);
        }

        [Fact]
        public async Task AddAsync_Stream_Uploads_And_Returns_Blob_Name_With_ContentType()
        {
            var blob = StorageTestHelpers.Blob("id1");
            _container.Setup(c => c.GetBlobClient("id1")).Returns(blob.Object);
            using var content = new MemoryStream(new byte[] { 1, 2 });

            var name = await _sut.AddAsync(string.Empty, content, "id1", "text/plain");

            Assert.Equal("id1", name);
            blob.Verify(
                b => b.UploadAsync(content, It.Is<BlobUploadOptions>(o => o.HttpHeaders.ContentType == "text/plain"), It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task AddAsync_Stream_Generates_Guid_Name_When_BlobId_Missing()
        {
            var blob = StorageTestHelpers.Blob("generated");
            string? requested = null;
            _container.Setup(c => c.GetBlobClient(It.IsAny<string>()))
                .Callback<string>(n => requested = n)
                .Returns(blob.Object);
            using var content = new MemoryStream();

            await _sut.AddAsync(content);

            Assert.True(Guid.TryParse(requested, out _));
        }

        [Fact]
        public async Task AddAsync_Bytes_Uploads_Content()
        {
            var blob = StorageTestHelpers.Blob("bytes");
            _container.Setup(c => c.GetBlobClient("bytes")).Returns(blob.Object);
            var uploaded = default(byte[]);
            blob.Setup(b => b.UploadAsync(It.IsAny<Stream>(), It.IsAny<BlobUploadOptions>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, BlobUploadOptions, CancellationToken>((s, _, __) =>
                {
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    uploaded = ms.ToArray();
                })
                .ReturnsAsync((Azure.Response<BlobContentInfo>)null!);

            var name = await _sut.AddAsync(new byte[] { 9, 8, 7 }, "bytes");

            Assert.Equal("bytes", name);
            Assert.Equal(new byte[] { 9, 8, 7 }, uploaded);
        }

        [Fact]
        public async Task AddAsync_Uri_Copies_Blob_And_Waits_For_Completion()
        {
            var blob = StorageTestHelpers.Blob("copied");
            _container.Setup(c => c.GetBlobClient("copied")).Returns(blob.Object);
            var operation = new Mock<CopyFromUriOperation>();
            operation.Setup(o => o.WaitForCompletionAsync(It.IsAny<CancellationToken>()))
                .Returns(new ValueTask<Azure.Response<long>>(StorageTestHelpers.Resp(1L)));
            var source = new Uri("https://example.test/source.bin");
            blob.Setup(b => b.StartCopyFromUriAsync(source, null, It.IsAny<CancellationToken>())).ReturnsAsync(operation.Object);
            blob.Setup(b => b.SetHttpHeadersAsync(It.IsAny<BlobHttpHeaders>(), null, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Azure.Response<BlobInfo>)null!);

            var name = await _sut.AddAsync(string.Empty, source, "copied", "image/png");

            Assert.Equal("copied", name);
            operation.Verify(o => o.WaitForCompletionAsync(It.IsAny<CancellationToken>()), Times.Once);
            blob.Verify(b => b.SetHttpHeadersAsync(It.Is<BlobHttpHeaders>(h => h.ContentType == "image/png"), null, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task AddAsync_Object_Serializes_Complex_Types_As_Json()
        {
            var blob = StorageTestHelpers.Blob("obj");
            _container.Setup(c => c.GetBlobClient("obj")).Returns(blob.Object);
            string? json = null;
            blob.Setup(b => b.UploadAsync(It.IsAny<Stream>(), It.IsAny<BlobUploadOptions>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, BlobUploadOptions, CancellationToken>((s, _, __) => json = new StreamReader(s).ReadToEnd())
                .ReturnsAsync((Azure.Response<BlobContentInfo>)null!);

            await _sut.AddAsync(new TestPayload { Name = "z", Count = 1 }, "obj");

            Assert.Equal("{\"Name\":\"z\",\"Count\":1}", json);
            blob.Verify(b => b.UploadAsync(It.IsAny<Stream>(), It.Is<BlobUploadOptions>(o => o.HttpHeaders.ContentType == "application/json"), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task AddAsync_Object_Stores_Simple_Types_As_Plain_Text()
        {
            var blob = StorageTestHelpers.Blob("txt");
            _container.Setup(c => c.GetBlobClient("txt")).Returns(blob.Object);
            string? text = null;
            blob.Setup(b => b.UploadAsync(It.IsAny<Stream>(), It.IsAny<BlobUploadOptions>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, BlobUploadOptions, CancellationToken>((s, _, __) => text = new StreamReader(s).ReadToEnd())
                .ReturnsAsync((Azure.Response<BlobContentInfo>)null!);

            await _sut.AddAsync(string.Empty, (object)"plain", "txt");

            Assert.Equal("plain", text);
            blob.Verify(b => b.UploadAsync(It.IsAny<Stream>(), It.Is<BlobUploadOptions>(o => o.HttpHeaders.ContentType == "text/plain"), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task AddAsync_Enum_Writes_Name_As_Plain_Text()
        {
            var blob = StorageTestHelpers.Blob("e");
            _container.Setup(c => c.GetBlobClient("e")).Returns(blob.Object);
            string? text = null;
            blob.Setup(b => b.UploadAsync(It.IsAny<Stream>(), It.IsAny<BlobUploadOptions>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, BlobUploadOptions, CancellationToken>((s, _, __) => text = new StreamReader(s).ReadToEnd())
                .ReturnsAsync((Azure.Response<BlobContentInfo>)null!);

            await _sut.AddAsync(string.Empty, (object)DayOfWeek.Friday, "e");

            Assert.Equal("Friday", text);
            blob.Verify(b => b.UploadAsync(It.IsAny<Stream>(), It.Is<BlobUploadOptions>(o => o.HttpHeaders.ContentType == "text/plain"), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetAsync_Enum_Reads_Name()
        {
            SetupBlobContent("k", "Friday");

            Assert.Equal(DayOfWeek.Friday, await _sut.GetAsync<DayOfWeek>("k", "k"));
        }

        // characterization: the legacy numeric Json form was readable before the enum change.
        [Fact]
        public async Task GetAsync_Enum_Reads_Legacy_Number()
        {
            SetupBlobContent("k", "\"2\"");
            Assert.Equal(DayOfWeek.Tuesday, await _sut.GetAsync<DayOfWeek>("k", "k"));

            SetupBlobContent("k", "2");
            Assert.Equal(DayOfWeek.Tuesday, await _sut.GetAsync<DayOfWeek>("k", "k"));
        }

        [Fact]
        public async Task GetAsync_Nullable_Enum_Reads_Name()
        {
            SetupBlobContent("k", "Tuesday");

            Assert.Equal(DayOfWeek.Tuesday, await _sut.GetAsync<DayOfWeek?>("k", "k"));
        }

        [Fact]
        public async Task Guid_RoundTrips()
        {
            var value = Guid.NewGuid();

            Assert.Equal(value, await RoundTripAsync(value));
        }

        [Fact]
        public async Task TimeSpan_RoundTrips()
        {
            var value = new TimeSpan(1, 2, 3, 4, 567) + TimeSpan.FromTicks(8901);

            Assert.Equal(value, await RoundTripAsync(value));
        }

        [Fact]
        public async Task DateTimeOffset_RoundTrips_Ticks_And_Offset()
        {
            var value = new DateTimeOffset(2026, 3, 4, 5, 6, 7, 123, TimeSpan.FromMinutes(330)).AddTicks(4567);

            var result = await RoundTripAsync(value);

            Assert.Equal(value.Ticks, result.Ticks);
            Assert.Equal(value.Offset, result.Offset);
        }

        [Fact]
        public async Task Nullable_Int_RoundTrips()
        {
            Assert.Equal(5, await RoundTripAsync<int?>(5));
        }

        // characterization: decimals keep their current-culture text.
        [Fact]
        public async Task Decimal_Under_German_Culture_Is_Stored_With_Comma_And_Reads_Back()
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                var blob = StorageTestHelpers.Blob("d");
                _container.Setup(c => c.GetBlobClient("d")).Returns(blob.Object);
                string? text = null;
                blob.Setup(b => b.UploadAsync(It.IsAny<Stream>(), It.IsAny<BlobUploadOptions>(), It.IsAny<CancellationToken>()))
                    .Callback<Stream, BlobUploadOptions, CancellationToken>((s, _, __) => text = new StreamReader(s).ReadToEnd())
                    .ReturnsAsync((Azure.Response<BlobContentInfo>)null!);

                await _sut.AddAsync(string.Empty, (object)1.5m, "d");
                Assert.Equal("1,5", text);

                SetupBlobContent("d", text!);
                Assert.Equal(1.5m, await _sut.GetAsync<decimal>("k", "d"));
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        // characterization: an unknown name is rejected (ArgumentException now, JsonException before).
        [Fact]
        public async Task GetAsync_Enum_Unknown_Name_Throws()
        {
            SetupBlobContent("k", "NotAMember");

            var ex = await Assert.ThrowsAnyAsync<Exception>(() => _sut.GetAsync<DayOfWeek>("k", "k"));

            Assert.True(ex is ArgumentException || ex is Newtonsoft.Json.JsonException, ex.ToString());
        }

        // characterization: undefined numbers are accepted, as on the legacy Json path.
        [Fact]
        public async Task GetAsync_Enum_Undefined_Number_Is_Accepted()
        {
            SetupBlobContent("k", "99");

            Assert.Equal((DayOfWeek)99, await _sut.GetAsync<DayOfWeek>("k", "k"));
        }

        [Fact]
        public async Task AddAsync_Rejects_Null_Arguments()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.AddAsync(string.Empty, (byte[])null!));
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.AddAsync(string.Empty, (Stream)null!));
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.AddAsync(string.Empty, (Uri)null!));
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.AddAsync(string.Empty, (object)null!, "id"));
            await Assert.ThrowsAsync<ArgumentNullException>(() => _sut.AddAsync(string.Empty, (object)null!, "id", Encoding.UTF8));
        }

        [Fact]
        public async Task AddBatchAsync_Adds_Every_Item_And_Returns_Ids()
        {
            _container.Setup(c => c.GetBlobClient(It.IsAny<string>()))
                .Returns<string>(n => StorageTestHelpers.Blob(string.Empty + n).Object);

            var ids = await _sut.AddBatchAsync(new[] { "a", "b", "c", "d" }, 2);

            Assert.Equal(4, ids.Count);
            Assert.All(ids, id => Assert.True(Guid.TryParse(id, out _)));
            _container.Verify(c => c.GetBlobClient(It.IsAny<string>()), Times.Exactly(4));
        }

        [Fact]
        public async Task AddBatchAsync_Partial_Last_Batch_Returns_One_Id_Per_Item()
        {
            _container.Setup(c => c.GetBlobClient(It.IsAny<string>()))
                .Returns<string>(n => StorageTestHelpers.Blob(string.Empty + n).Object);

            var ids = await _sut.AddBatchAsync(new[] { "a", "b", "c" }, 2);

            Assert.Equal(3, ids.Count);
        }

        [Fact]
        public async Task AddBatchAsync_Rejects_Non_Positive_BatchSize()
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _sut.AddBatchAsync(new[] { "a" }, 0));
        }

        [Fact]
        public async Task DeleteAsync_Deletes_Existing_Blob()
        {
            var blob = StorageTestHelpers.Blob("del");
            blob.Setup(b => b.DeleteIfExistsAsync(It.IsAny<DeleteSnapshotsOption>(), null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(true));
            _container.Setup(c => c.GetBlobClient("del")).Returns(blob.Object);

            Assert.True(await _sut.DeleteAsync("del"));
            blob.Verify(b => b.DeleteIfExistsAsync(It.IsAny<DeleteSnapshotsOption>(), null, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_Returns_False_When_Blob_Missing()
        {
            var blob = StorageTestHelpers.Blob("gone");
            blob.Setup(b => b.DeleteIfExistsAsync(It.IsAny<DeleteSnapshotsOption>(), null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.Resp(false));
            _container.Setup(c => c.GetBlobClient("gone")).Returns(blob.Object);

            Assert.False(await _sut.DeleteAsync("gone"));
        }

        [Fact]
        public async Task SaveAsync_Writes_File_Creating_Directory()
        {
            var dir = Path.Combine(Path.GetTempPath(), "bet-" + Guid.NewGuid().ToString("N"));
            try
            {
                await _sut.SaveAsync(new byte[] { 5, 6 }, dir, "f.bin");

                Assert.Equal(new byte[] { 5, 6 }, File.ReadAllBytes(Path.Combine(dir, "f.bin")));
            }
            finally
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
        }

        private static StorageBlob<StorageBlobOptions> Create(StorageBlobOptions options, StorageAccountOptions account)
        {
            return new StorageBlob<StorageBlobOptions>(
                StorageTestHelpers.Monitor(options).Object,
                StorageTestHelpers.AccountFactory(account).Object,
                NullLogger<StorageBlob<StorageBlobOptions>>.Instance);
        }

        private async Task<T> RoundTripAsync<T>(T value)
        {
            var blob = StorageTestHelpers.Blob("rt");
            _container.Setup(c => c.GetBlobClient("rt")).Returns(blob.Object);
            string? text = null;
            blob.Setup(b => b.UploadAsync(It.IsAny<Stream>(), It.IsAny<BlobUploadOptions>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, BlobUploadOptions, CancellationToken>((s, _, __) => text = new StreamReader(s).ReadToEnd())
                .ReturnsAsync((Azure.Response<BlobContentInfo>)null!);

            await _sut.AddAsync(string.Empty, (object)value!, "rt");
            SetupBlobContent("rt", text!);

            return await _sut.GetAsync<T>("k", "rt");
        }

        private void SetupBlobContent(string blobName, string content)
        {
            var blob = StorageTestHelpers.Blob(string.Empty + blobName);
            blob.Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(StorageTestHelpers.Resp(true));
            blob.Setup(b => b.DownloadToAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, CancellationToken>((s, _) =>
                {
                    var bytes = Encoding.UTF8.GetBytes(content);
                    s.Write(bytes, 0, bytes.Length);
                })
                .ReturnsAsync(StorageTestHelpers.RawResponse());
            _container.Setup(c => c.GetBlobClient(blobName)).Returns(blob.Object);
        }

        private sealed class StubHandler : System.Net.Http.HttpMessageHandler
        {
            private readonly List<Uri> _requests;

            public StubHandler(List<Uri> requests) => _requests = requests;

            protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken cancellationToken)
            {
                _requests.Add(request.RequestUri!);
                return Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.Created) { Content = new System.Net.Http.StringContent(string.Empty) });
            }
        }
    }
}
