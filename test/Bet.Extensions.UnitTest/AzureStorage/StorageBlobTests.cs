using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;

using Microsoft.Azure.Storage.Blob;
using Microsoft.Extensions.Logging.Abstractions;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class StorageBlobTests
    {
        private readonly Mock<CloudBlobContainer> _container = StorageTestHelpers.Container();

        private readonly StorageBlob<StorageBlobOptions> _sut;

        public StorageBlobTests()
        {
            var options = new StorageBlobOptions { ContainerName = "models" };
            _sut = Create(options, new StorageAccountOptions());
            foreach (var key in new[] { string.Empty, "k" })
            {
                StorageTestHelpers.Inject<Lazy<Task<CloudBlobContainer>>>(
                    _sut,
                    "_namedContainers",
                    key,
                    new Lazy<Task<CloudBlobContainer>>(() => Task.FromResult(_container.Object)));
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
        public async Task GetNamedContainer_Without_CloudStorageAccount_Throws_NullReference()
        {
            var sut = Create(new StorageBlobOptions { ContainerName = "c" }, new StorageAccountOptions());

            var lazy = sut.GetNamedContainer("x");

            await Assert.ThrowsAsync<NullReferenceException>(() => lazy.Value);
            Assert.Same(lazy, sut.GetNamedContainer("x"));
        }

        [Fact]
        public async Task GetAllAsync_Collects_Block_Blobs_Across_Segments()
        {
            var b1 = StorageTestHelpers.Blob("container/a").Object;
            var b2 = StorageTestHelpers.Blob("container/b").Object;
            var token = new BlobContinuationToken();
            _container.SetupSequence(c => c.ListBlobsSegmentedAsync("pre", It.IsAny<BlobContinuationToken>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.BlobSegment(new IListBlobItem[] { b1 }, token))
                .ReturnsAsync(StorageTestHelpers.BlobSegment(new IListBlobItem[] { b2 }, null));

            var result = (await _sut.GetAllAsync(string.Empty, "pre")).ToList();

            Assert.Equal(new[] { b1, b2 }, result);
        }

        [Fact]
        public async Task GetAllAsync_Default_Overload_Returns_Empty_For_Empty_Container()
        {
            _container.Setup(c => c.ListBlobsSegmentedAsync(string.Empty, It.IsAny<BlobContinuationToken>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(StorageTestHelpers.BlobSegment(new IListBlobItem[0], null));

            var result = await _sut.GetAllAsync();

            Assert.Empty(result);
        }

        [Fact]
        public async Task GetAsync_Returns_Null_When_Blob_Does_Not_Exist()
        {
            var blob = StorageTestHelpers.Blob("container/missing");
            blob.Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);
            _container.Setup(c => c.GetBlobReference("missing")).Returns(blob.Object);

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
            var blob = StorageTestHelpers.Blob("container/bad");
            blob.Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
            blob.Setup(b => b.DownloadToStreamAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
            _container.Setup(c => c.GetBlobReference("bad")).Returns(blob.Object);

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
        public async Task GetBlobAsync_Returns_Block_Blob_Reference()
        {
            var blob = StorageTestHelpers.Blob("container/ref").Object;
            _container.Setup(c => c.GetBlockBlobReference("ref")).Returns(blob);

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
            var blob = StorageTestHelpers.Blob("container/k");
            blob.Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);
            _container.Setup(c => c.GetBlobReference("k")).Returns(blob.Object);

            Assert.Null(await _sut.GetAsync<TestPayload>("k", "k"));

            SetupBlobContent("k", string.Empty);

            Assert.Null(await _sut.GetAsync<TestPayload>("k", "k"));
        }

        [Fact(Skip = "BUG: GetAsync<T>(blobName) forwards (named, blobName) to GetAsync in swapped order so the default-account overload always throws — src/Bet.Extensions.AzureStorage/StorageBlob.cs:196")]
        public async Task GetAsync_Generic_Default_Overload_Reads_Named_Blob()
        {
            SetupBlobContent("k", "{\"Name\":\"n\",\"Count\":3}");

            var result = await _sut.GetAsync<TestPayload>("k");

            Assert.Equal("n", result.Name);
        }

        [Fact]
        public async Task AddAsync_Stream_Uploads_And_Returns_Blob_Name_With_ContentType()
        {
            var blob = StorageTestHelpers.Blob("container/id1");
            _container.Setup(c => c.GetBlockBlobReference("id1")).Returns(blob.Object);
            using var content = new MemoryStream(new byte[] { 1, 2 });

            var name = await _sut.AddAsync(string.Empty, content, "id1", "text/plain");

            Assert.Equal("id1", name);
            Assert.Equal("text/plain", blob.Object.Properties.ContentType);
            blob.Verify(b => b.UploadFromStreamAsync(content, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task AddAsync_Stream_Generates_Guid_Name_When_BlobId_Missing()
        {
            var blob = StorageTestHelpers.Blob("container/generated");
            string? requested = null;
            _container.Setup(c => c.GetBlockBlobReference(It.IsAny<string>()))
                .Callback<string>(n => requested = n)
                .Returns(blob.Object);
            using var content = new MemoryStream();

            await _sut.AddAsync(content);

            Assert.True(Guid.TryParse(requested, out _));
        }

        [Fact]
        public async Task AddAsync_Bytes_Uploads_Content()
        {
            var blob = StorageTestHelpers.Blob("container/bytes");
            _container.Setup(c => c.GetBlockBlobReference("bytes")).Returns(blob.Object);
            byte[]? uploaded = null;
            blob.Setup(b => b.UploadFromStreamAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, CancellationToken>((s, _) =>
                {
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    uploaded = ms.ToArray();
                })
                .Returns(Task.CompletedTask);

            var name = await _sut.AddAsync(new byte[] { 9, 8, 7 }, "bytes");

            Assert.Equal("bytes", name);
            Assert.Equal(new byte[] { 9, 8, 7 }, uploaded);
        }

        [Fact]
        public async Task AddAsync_Bytes_Throws_ApplicationException_When_Upload_Returns_Null()
        {
            _container.Setup(c => c.GetBlockBlobReference(It.IsAny<string>())).Returns((CloudBlockBlob)null!);

            await Assert.ThrowsAsync<ApplicationException>(() => _sut.AddAsync(new byte[] { 1 }, "x"));
        }

        [Fact]
        public async Task AddAsync_Object_Serializes_Complex_Types_As_Json()
        {
            var blob = StorageTestHelpers.Blob("container/obj");
            _container.Setup(c => c.GetBlockBlobReference("obj")).Returns(blob.Object);
            string? json = null;
            blob.Setup(b => b.UploadFromStreamAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, CancellationToken>((s, _) => json = new StreamReader(s).ReadToEnd())
                .Returns(Task.CompletedTask);

            await _sut.AddAsync(new TestPayload { Name = "z", Count = 1 }, "obj");

            Assert.Equal("{\"Name\":\"z\",\"Count\":1}", json);
            Assert.Equal("application/json", blob.Object.Properties.ContentType);
        }

        [Fact]
        public async Task AddAsync_Object_Stores_Simple_Types_As_Plain_Text()
        {
            var blob = StorageTestHelpers.Blob("container/txt");
            _container.Setup(c => c.GetBlockBlobReference("txt")).Returns(blob.Object);
            string? text = null;
            blob.Setup(b => b.UploadFromStreamAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, CancellationToken>((s, _) => text = new StreamReader(s).ReadToEnd())
                .Returns(Task.CompletedTask);

            await _sut.AddAsync(string.Empty, (object)"plain", "txt");

            Assert.Equal("plain", text);
            Assert.Equal("text/plain", blob.Object.Properties.ContentType);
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
            _container.Setup(c => c.GetBlockBlobReference(It.IsAny<string>()))
                .Returns<string>(n => StorageTestHelpers.Blob("container/" + n).Object);

            var ids = await _sut.AddBatchAsync(new[] { "a", "b", "c", "d" }, 2);

            Assert.Equal(4, ids.Count);
            Assert.All(ids, id => Assert.True(Guid.TryParse(id, out _)));
            _container.Verify(c => c.GetBlockBlobReference(It.IsAny<string>()), Times.Exactly(4));
        }

        [Fact(Skip = "BUG: Batch() pads the last partial chunk with default values so AddBatchAsync returns an extra empty id — src/Bet.Extensions/CollectionExtensions.cs:22")]
        public async Task AddBatchAsync_Partial_Last_Batch_Returns_One_Id_Per_Item()
        {
            _container.Setup(c => c.GetBlockBlobReference(It.IsAny<string>()))
                .Returns<string>(n => StorageTestHelpers.Blob("container/" + n).Object);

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
            var blob = StorageTestHelpers.Blob("container/del");
            blob.Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _container.Setup(c => c.GetBlockBlobReference("del")).Returns(blob.Object);

            Assert.True(await _sut.DeleteAsync("del"));
            blob.Verify(b => b.DeleteAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_Returns_False_When_Blob_Missing()
        {
            var blob = StorageTestHelpers.Blob("container/gone");
            blob.Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);
            _container.Setup(c => c.GetBlockBlobReference("gone")).Returns(blob.Object);

            Assert.False(await _sut.DeleteAsync("gone"));
            blob.Verify(b => b.DeleteAsync(It.IsAny<CancellationToken>()), Times.Never);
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

        private void SetupBlobContent(string blobName, string content)
        {
            var blob = StorageTestHelpers.Blob("container/" + blobName);
            blob.Setup(b => b.ExistsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
            blob.Setup(b => b.DownloadToStreamAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, CancellationToken>((s, _) =>
                {
                    var bytes = Encoding.UTF8.GetBytes(content);
                    s.Write(bytes, 0, bytes.Length);
                })
                .Returns(Task.CompletedTask);
            _container.Setup(c => c.GetBlobReference(blobName)).Returns(blob.Object);
        }
    }
}
