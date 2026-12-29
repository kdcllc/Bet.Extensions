using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class StorageFileTests
    {
        [Fact]
        public void FileInfo_For_Missing_Blob_Reports_Not_Existing()
        {
            var blob = StorageTestHelpers.Blob("folder/file.txt");
            blob.Setup(b => b.Exists(default)).Returns(StorageTestHelpers.Resp(false));

            var info = new StorageFileInfo(blob.Object);

            Assert.False(info.Exists);
            Assert.Equal(-1, info.Length);
            Assert.Null(info.PhysicalPath);
            Assert.False(info.IsDirectory);
            Assert.Equal("file.txt", info.Name);
        }

        [Fact]
        public void FileInfo_For_Existing_Blob_Reads_Properties()
        {
            var modified = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero);
            var blob = StorageTestHelpers.Blob("file.txt");
            blob.Setup(b => b.Exists(default)).Returns(StorageTestHelpers.Resp(true));
            blob.Setup(b => b.GetProperties(null, default))
                .Returns(StorageTestHelpers.Resp(BlobsModelFactory.BlobProperties(contentLength: 42, lastModified: modified)));

            var info = new StorageFileInfo(blob.Object);

            Assert.True(info.Exists);
            Assert.Equal("file.txt", info.Name);
            Assert.Equal(42, info.Length);
            Assert.Equal(modified, info.LastModified);
        }

        [Fact]
        public void FileInfo_CreateReadStream_Downloads_And_Rewinds()
        {
            var blob = StorageTestHelpers.Blob("file.txt");
            blob.Setup(b => b.Exists(default)).Returns(StorageTestHelpers.Resp(true));
            blob.Setup(b => b.GetProperties(null, default))
                .Returns(StorageTestHelpers.Resp(BlobsModelFactory.BlobProperties(contentLength: 3)));
            blob.Setup(b => b.DownloadTo(It.IsAny<Stream>()))
                .Callback<Stream>(s => s.Write(new byte[] { 1, 2, 3 }, 0, 3))
                .Returns(StorageTestHelpers.RawResponse());

            using var stream = new StorageFileInfo(blob.Object).CreateReadStream();

            Assert.Equal(0, stream.Position);
            Assert.Equal(3, stream.Length);
        }

        [Fact]
        public void FileInfo_For_Directory_Uses_Prefix_And_Cannot_Be_Read()
        {
            var container = new Mock<BlobContainerClient>();
            container.SetupGet(c => c.Uri).Returns(new Uri("https://acct.blob.core.windows.net/container"));
            var item = BlobsModelFactory.BlobHierarchyItem("parent/folder/", null);

            var info = new StorageFileInfo(container.Object, item);

            Assert.True(info.Exists);
            Assert.True(info.IsDirectory);
            Assert.Equal("folder", info.Name);
            Assert.Equal("https://acct.blob.core.windows.net/parent/folder/", info.PhysicalPath);
            Assert.Throws<NullReferenceException>(() => info.CreateReadStream());
        }

        [Fact]
        public void FileInfo_For_Listed_Blob_Uses_Listing_Metadata()
        {
            var modified = new DateTimeOffset(2024, 5, 6, 0, 0, 0, TimeSpan.Zero);
            var container = new Mock<BlobContainerClient>();
            var item = BlobsModelFactory.BlobHierarchyItem(
                null,
                BlobsModelFactory.BlobItem("dir/a.txt", properties: BlobsModelFactory.BlobItemProperties(false, contentLength: 7, lastModified: modified)));

            var info = new StorageFileInfo(container.Object, item);

            Assert.True(info.Exists);
            Assert.False(info.IsDirectory);
            Assert.Equal("a.txt", info.Name);
            Assert.Equal(7, info.Length);
            Assert.Equal(modified, info.LastModified);
        }

        [Fact]
        public void DirectoryContents_Lists_Hierarchy_Items_And_Normalizes_Prefix()
        {
            var container = new Mock<BlobContainerClient>();
            container.SetupGet(c => c.Uri).Returns(new Uri("https://acct.blob.core.windows.net/container"));
            container.Setup(c => c.GetBlobsByHierarchy(BlobTraits.None, BlobStates.None, "/", "dir/", default))
                .Returns(StorageTestHelpers.Pages<BlobHierarchyItem>(
                    new[]
                    {
                        BlobsModelFactory.BlobHierarchyItem("dir/sub/", null),
                        BlobsModelFactory.BlobHierarchyItem(null, BlobsModelFactory.BlobItem("dir/a.txt")),
                    }));

            var contents = new StorageDirectoryContents(container.Object, "dir");

            Assert.True(contents.Exists);
            Assert.Equal(new[] { "sub", "a.txt" }, contents.Select(c => c.Name));
        }

        [Fact]
        public void DirectoryContents_Of_Empty_Prefix_Does_Not_Exist()
        {
            var container = new Mock<BlobContainerClient>();
            container.Setup(c => c.GetBlobsByHierarchy(BlobTraits.None, BlobStates.None, "/", "nothing/", default))
                .Returns(StorageTestHelpers.Pages<BlobHierarchyItem>(new BlobHierarchyItem[0]));

            Assert.False(new StorageDirectoryContents(container.Object, "nothing").Exists);
        }

        [Fact]
        public void FileProvider_Watch_Returns_Null_Change_Token()
        {
            var provider = new StorageFileProvider(new Mock<BlobContainerClient>().Object);

            var token = provider.Watch("*");

            Assert.False(token.HasChanged);
            Assert.False(token.ActiveChangeCallbacks);
        }

        [Fact]
        public void FileProvider_Resolves_Container_From_Account_Clients()
        {
            var container = new Mock<BlobContainerClient>();
            var clients = new Mock<StorageAccountClients>();
            clients.Setup(c => c.GetBlobContainerClient("static")).Returns(container.Object);

            var provider = new StorageFileProvider(StorageTestHelpers.AccountOptions(clients), "static");

            Assert.NotNull(provider);
            clients.Verify(c => c.GetBlobContainerClient("static"), Times.Once);
        }

        [Fact]
        public void FileProvider_Without_Account_Throws()
        {
            Assert.Throws<ArgumentException>(() => new StorageFileProvider(new StorageAccountOptions(), "c"));
        }
    }
}
