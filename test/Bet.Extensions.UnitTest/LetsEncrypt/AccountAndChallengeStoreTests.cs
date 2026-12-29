using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;
using Bet.Extensions.LetsEncrypt.Account.Stores;
using Bet.Extensions.LetsEncrypt.Order.Stores;

using Certes;

using Microsoft.Extensions.Options;
using MsOptions = Microsoft.Extensions.Options.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.LetsEncrypt
{
    public class AccountAndChallengeStoreTests
    {
        public class Item
        {
            public string Token { get; set; }

            public int Count { get; set; }
        }

        [Fact]
        public async Task FileAccountStore_Save_Load_Roundtrips_Key()
        {
            var root = LetsEncryptTestHelpers.NewTempDir();
            try
            {
                var store = new FileAcmeAccountStore(MsOptions.Create(new FileAcmeAccountStoreOptions { RootPath = root, Configured = true }));
                Assert.True(store.Configured);
                var key = KeyFactory.NewKey(Certes.KeyAlgorithm.ES256);

                await store.SaveAsync(key, "example.com", CancellationToken.None);
                var loaded = await store.LoadAsync("example.com", CancellationToken.None);

                Assert.Equal(key.ToPem(), loaded.ToPem());
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task FileAccountStore_Load_Missing_Returns_Null()
        {
            var root = LetsEncryptTestHelpers.NewTempDir();
            try
            {
                var store = new FileAcmeAccountStore(MsOptions.Create(new FileAcmeAccountStoreOptions { RootPath = root }));
                Assert.Null(await store.LoadAsync("none", CancellationToken.None));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task AzureAccountStore_Load_Parses_Pem_From_Blob()
        {
            var key = KeyFactory.NewKey(Certes.KeyAlgorithm.ES256);
            var storage = new Mock<IStorageBlob<StorageBlobOptions>>();
            storage.Setup(x => x.GetBytesAsync("opt-account", "d.com", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Encoding.UTF8.GetBytes(key.ToPem()));
            var store = new AzureAcmeAccountStore(MsOptions.Create(new AzureAcmeAccountStoreOptions { NamedOption = "opt", Configured = true }), storage.Object);

            Assert.True(store.Configured);
            var loaded = await store.LoadAsync("d.com", CancellationToken.None);
            Assert.Equal(key.ToPem(), loaded.ToPem());
        }

        [Fact]
        public async Task AzureAccountStore_Load_Missing_Returns_Null()
        {
            var storage = new Mock<IStorageBlob<StorageBlobOptions>>();
            storage.Setup(x => x.GetBytesAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((byte[])null);
            var store = new AzureAcmeAccountStore(MsOptions.Create(new AzureAcmeAccountStoreOptions()), storage.Object);
            Assert.Null(await store.LoadAsync("d.com", CancellationToken.None));
        }

        [Fact]
        public async Task AzureAccountStore_Save_Writes_Pem_Bytes()
        {
            var key = KeyFactory.NewKey(Certes.KeyAlgorithm.ES256);
            byte[] written = null;
            var storage = new Mock<IStorageBlob<StorageBlobOptions>>();
            storage.Setup(x => x.AddAsync("opt-account", It.IsAny<byte[]>(), "d.com", null, It.IsAny<CancellationToken>()))
                .Callback<string, byte[], string, string, CancellationToken>((_, b, _, _, _) => written = b)
                .ReturnsAsync("id");
            var store = new AzureAcmeAccountStore(MsOptions.Create(new AzureAcmeAccountStoreOptions { NamedOption = "opt" }), storage.Object);

            await store.SaveAsync(key, "d.com", CancellationToken.None);

            Assert.Equal(key.ToPem(), Encoding.UTF8.GetString(written));
        }

        [Fact]
        public void AzureAccountStore_Null_Storage_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new AzureAcmeAccountStore(MsOptions.Create(new AzureAcmeAccountStoreOptions()), null));
        }

        [Fact]
        public async Task InMemoryChallengeStore_Save_Load_Delete()
        {
            var store = new InMemoryChallengeStore(MsOptions.Create(new ChallengeStoreOptions { Configured = true }));
            Assert.True(store.Configured);

            await store.SaveAsync(new Item { Token = "t", Count = 2 }, "Key", CancellationToken.None);
            var loaded = await store.LoadAsync<Item>("key", CancellationToken.None);
            Assert.Equal("t", loaded.Token);
            Assert.Equal(2, loaded.Count);

            await store.SaveAsync(new Item { Token = "t2" }, "KEY", CancellationToken.None);
            Assert.Equal("t2", (await store.LoadAsync<Item>("Key", CancellationToken.None)).Token);

            await store.DeleteAsync("key", CancellationToken.None);
            Assert.Null(await store.LoadAsync<Item>("key", CancellationToken.None));
        }

        [Fact]
        public async Task FileChallengeStore_Save_Load_Delete()
        {
            var root = LetsEncryptTestHelpers.NewTempDir();
            try
            {
                var store = new FileChallengeStore(MsOptions.Create(new FileChallengeStoreOptions { RootPath = root, Configured = true }));
                Assert.True(store.Configured);

                await store.SaveAsync(new Item { Token = "t", Count = 5 }, "chal", CancellationToken.None);
                Assert.True(File.Exists(Path.Combine(root, "chal")));
                var loaded = await store.LoadAsync<Item>("chal", CancellationToken.None);
                Assert.Equal(5, loaded.Count);

                await store.DeleteAsync("chal", CancellationToken.None);
                Assert.False(File.Exists(Path.Combine(root, "chal")));
                Assert.Null(await store.LoadAsync<Item>("chal", CancellationToken.None));

                // deleting a missing item is a no-op
                await store.DeleteAsync("chal", CancellationToken.None);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }
    }
}
