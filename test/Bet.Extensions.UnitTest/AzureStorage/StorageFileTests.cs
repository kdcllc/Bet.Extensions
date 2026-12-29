using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;

using Microsoft.Azure.Storage;
using Microsoft.Azure.Storage.Blob;
using Microsoft.Extensions.FileProviders;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    public class StorageFileTests
    {
        [Fact]
        public void FileInfo_For_Missing_Blob_Reports_Not_Existing()
        {
            var blob = StorageTestHelpers.Blob("container/folder/file.txt");
            blob.Setup(b => b.Exists(null, null)).Returns(false);

            var info = new StorageFileInfo(blob.Object);

            Assert.False(info.Exists);
            Assert.Equal(-1, info.Length);
            Assert.Null(info.PhysicalPath);
            Assert.False(info.IsDirectory);
            Assert.Equal("file.txt", info.Name);
        }

        [Fact]
        public void FileInfo_For_Existing_Blob_Fetches_Attributes()
        {
            var blob = StorageTestHelpers.Blob("container/file.txt");
            blob.Setup(b => b.Exists(null, null)).Returns(true);

            var info = new StorageFileInfo(blob.Object);

            Assert.True(info.Exists);
            Assert.Equal("file.txt", info.Name);
            Assert.Equal(DateTimeOffset.MinValue, info.LastModified);
            blob.Verify(b => b.FetchAttributes(null, null, null), Times.Once);
        }

        [Fact]
        public void FileInfo_CreateReadStream_Downloads_And_Rewinds()
        {
            var blob = StorageTestHelpers.Blob("container/file.txt");
            blob.Setup(b => b.Exists(null, null)).Returns(true);
            blob.Setup(b => b.DownloadToStream(It.IsAny<Stream>(), null, null, null))
                .Callback<Stream, AccessCondition, BlobRequestOptions, OperationContext>((s, _, __, ___) => s.Write(new byte[] { 1, 2, 3 }, 0, 3));

            using var stream = new StorageFileInfo(blob.Object).CreateReadStream();

            Assert.Equal(0, stream.Position);
            Assert.Equal(3, stream.Length);
        }

        [Fact]
        public void FileInfo_For_Directory_Uses_Prefix_And_Cannot_Be_Read()
        {
            var container = new CloudBlobContainer(StorageTestHelpers.BlobUri("container"));
            var directory = container.GetDirectoryReference("folder");

            var info = new StorageFileInfo(directory);

            Assert.True(info.Exists);
            Assert.True(info.IsDirectory);
            Assert.Equal("folder", info.Name);
            Assert.Equal(directory.StorageUri.PrimaryUri.ToString(), info.PhysicalPath);
            Assert.Throws<NullReferenceException>(() => info.CreateReadStream());
        }

        [Fact]
        public void FileProvider_Watch_Returns_Null_Change_Token()
        {
            var provider = CreateProvider();

            var token = provider.Watch("*");

            Assert.False(token.HasChanged);
            Assert.False(token.ActiveChangeCallbacks);
        }

        [Fact]
        public void FileProvider_Without_Account_Throws()
        {
            Assert.Throws<NullReferenceException>(() => new StorageFileProvider(new StorageAccountOptions(), "c"));
        }

        private static StorageFileProvider CreateProvider()
        {
            var options = new StorageAccountOptions
            {
                CloudStorageAccount = new Lazy<Task<CloudStorageAccount>>(() => Task.FromResult(CloudStorageAccount.DevelopmentStorageAccount)),
            };

            return new StorageFileProvider(options, "container");
        }
    }
}
