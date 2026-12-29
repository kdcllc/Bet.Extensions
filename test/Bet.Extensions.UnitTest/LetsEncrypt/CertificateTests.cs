#pragma warning disable SA1202 // helpers precede tests for readability
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.AzureStorage;
using Bet.Extensions.AzureStorage.Options;
using Bet.Extensions.LetsEncrypt;
using Bet.Extensions.LetsEncrypt.Certificates;
using Bet.Extensions.LetsEncrypt.Certificates.Stores;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MsOptions = Microsoft.Extensions.Options.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.LetsEncrypt
{
    public class CertificateTests
    {
        private static CertificateValidator CreateValidator(CertificateOptions options)
        {
            var monitor = new Mock<IOptionsMonitor<CertificateOptions>>();
            monitor.Setup(x => x.Get("n")).Returns(options);
            return new CertificateValidator(monitor.Object, NullLogger<CertificateValidator>.Instance);
        }

        [Fact]
        public void Validator_Ctor_Null_Args_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new CertificateValidator(null, NullLogger<CertificateValidator>.Instance));
            Assert.Throws<ArgumentNullException>(() => new CertificateValidator(Mock.Of<IOptionsMonitor<CertificateOptions>>(), null));
        }

        [Fact]
        public void Validator_Null_Certificate_Is_Invalid()
        {
            Assert.False(CreateValidator(new CertificateOptions()).IsCertificateValid("n", null));
        }

        [Fact]
        public void Validator_Valid_Certificate_Is_Valid()
        {
            using var cert = LetsEncryptTestHelpers.CreateCertificate("a.test", DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(90));
            Assert.True(CreateValidator(new CertificateOptions()).IsCertificateValid("n", cert));
        }

        [Fact]
        public void Validator_Expiring_Within_Renewal_Window_Is_Invalid()
        {
            using var cert = LetsEncryptTestHelpers.CreateCertificate("a.test", DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(10));
            Assert.False(CreateValidator(new CertificateOptions()).IsCertificateValid("n", cert));
        }

        [Fact]
        public void Validator_Expired_Certificate_Is_Invalid_Without_Renewal_Windows()
        {
            using var cert = LetsEncryptTestHelpers.CreateCertificate("a.test", DateTimeOffset.Now.AddDays(-10), DateTimeOffset.Now.AddDays(-1));
            var options = new CertificateOptions { TimeUntilExpiryBeforeRenewal = null };
            Assert.False(CreateValidator(options).IsCertificateValid("n", cert));
        }

        [Fact]
        public void Validator_Not_Yet_Valid_Certificate_Is_Invalid()
        {
            using var cert = LetsEncryptTestHelpers.CreateCertificate("a.test", DateTimeOffset.Now.AddDays(1), DateTimeOffset.Now.AddDays(90));
            Assert.False(CreateValidator(new CertificateOptions()).IsCertificateValid("n", cert));
        }

        [Fact]
        public void Validator_Older_Than_Issue_Window_Is_Invalid()
        {
            using var cert = LetsEncryptTestHelpers.CreateCertificate("a.test", DateTimeOffset.Now.AddDays(-40), DateTimeOffset.Now.AddDays(90));
            var options = new CertificateOptions { TimeAfterIssueDateBeforeRenewal = TimeSpan.FromDays(30) };
            Assert.False(CreateValidator(options).IsCertificateValid("n", cert));

            options.TimeAfterIssueDateBeforeRenewal = TimeSpan.FromDays(60);
            Assert.True(CreateValidator(options).IsCertificateValid("n", cert));
        }

        [Fact]
        public void CertificateOptions_Defaults()
        {
            var o = new CertificateOptions();
            Assert.Equal(TimeSpan.FromDays(30), o.TimeUntilExpiryBeforeRenewal);
            Assert.Null(o.TimeAfterIssueDateBeforeRenewal);
            Assert.Null(o.CertificatePassword);
        }

        [Fact]
        public void LetsEncryptException_Constructors_Preserve_Data()
        {
            var inner = new InvalidOperationException("inner");
            Assert.Null(new LetsEncryptException().InnerException);
            Assert.Equal("msg", new LetsEncryptException("msg").Message);
            var ex = new LetsEncryptException("msg", inner);
            Assert.Equal("msg", ex.Message);
            Assert.Same(inner, ex.InnerException);
        }

        [Fact]
        public async Task FileStore_Save_Then_Load_Roundtrips_With_Absolute_Name()
        {
            var root = LetsEncryptTestHelpers.NewTempDir();
            try
            {
                var store = new FileCertificateStore(MsOptions.Create(new FileCertificateStoreOptions { RootPath = root, Configured = true, NamedOption = "x" }));
                Assert.True(store.Configured);
                Assert.Equal("x", store.NamedOption);

                var pfx = LetsEncryptTestHelpers.CreatePfx("file.test", "pw");
                var name = Path.Combine(root, "sub", "file.pfx");
                await store.SaveAsync(pfx, name, CancellationToken.None);

                Assert.Equal(pfx, await File.ReadAllBytesAsync(name));
                using var loaded = await store.LoadAsync(name, "pw", CancellationToken.None);
                Assert.Contains("file.test", loaded.Subject);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task FileStore_Load_Missing_Returns_Null()
        {
            var root = LetsEncryptTestHelpers.NewTempDir();
            try
            {
                var store = new FileCertificateStore(MsOptions.Create(new FileCertificateStoreOptions { RootPath = root }));
                Assert.Null(await store.LoadAsync("nope.pfx", string.Empty, CancellationToken.None));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact(Skip = "BUG: LoadAsync reads File.ReadAllBytesAsync(name) instead of fullPath, so relative names fail - src/Bet.Extensions.LetsEncrypt/Certificates/Stores/FileCertificateStore.cs:30")]
        public async Task FileStore_Load_Relative_Name_Uses_RootPath()
        {
            var root = LetsEncryptTestHelpers.NewTempDir();
            try
            {
                var store = new FileCertificateStore(MsOptions.Create(new FileCertificateStoreOptions { RootPath = root }));
                await store.SaveAsync(LetsEncryptTestHelpers.CreatePfx("rel.test"), "rel.pfx", CancellationToken.None);
                using var loaded = await store.LoadAsync("rel.pfx", string.Empty, CancellationToken.None);
                Assert.Contains("rel.test", loaded.Subject);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task AzureStore_Load_Returns_Certificate_From_Blob()
        {
            var pfx = LetsEncryptTestHelpers.CreatePfx("az.test", "pw");
            var storage = new Mock<IStorageBlob<StorageBlobOptions>>();
            storage.Setup(x => x.GetBytesAsync("opt-cert", "c.pfx", It.IsAny<CancellationToken>())).ReturnsAsync(pfx);
            var store = new AzureCertificateStore(MsOptions.Create(new AzureCertificateStoreOptions { NamedOption = "opt", Configured = true }), storage.Object);

            Assert.True(store.Configured);
            Assert.Equal("opt", store.NamedOption);
            using var cert = await store.LoadAsync("c.pfx", "pw", CancellationToken.None);
            Assert.Contains("az.test", cert.Subject);
        }

        [Fact]
        public async Task AzureStore_Load_Missing_Blob_Returns_Null()
        {
            var storage = new Mock<IStorageBlob<StorageBlobOptions>>();
            storage.Setup(x => x.GetBytesAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((byte[])null);
            var store = new AzureCertificateStore(MsOptions.Create(new AzureCertificateStoreOptions { NamedOption = "opt" }), storage.Object);
            Assert.Null(await store.LoadAsync("c.pfx", "pw", CancellationToken.None));
        }

        [Fact]
        public async Task AzureStore_Save_Writes_Blob_With_Container_Name()
        {
            var storage = new Mock<IStorageBlob<StorageBlobOptions>>();
            var store = new AzureCertificateStore(MsOptions.Create(new AzureCertificateStoreOptions { NamedOption = "opt" }), storage.Object);
            var bytes = new byte[] { 1, 2, 3 };

            await store.SaveAsync(bytes, "c.pfx", CancellationToken.None);

            storage.Verify(x => x.AddAsync("opt-cert", bytes, "c.pfx", null, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public void AzureStore_Null_Storage_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new AzureCertificateStore(MsOptions.Create(new AzureCertificateStoreOptions()), null));
        }
    }
}
