using System;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.LetsEncrypt.Certificates.Stores;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MsOptions = Microsoft.Extensions.Options.Options;

using Xunit;

namespace Bet.Extensions.UnitTest.LetsEncrypt
{
    public class X509CertCertificateStoreTests
    {
        [Fact]
        public async Task Save_Then_Load_Returns_Longest_Lived_Certificate_And_Missing_Returns_Null()
        {
            var cn = "bet-le-" + Guid.NewGuid().ToString("N") + ".test";
            using var shortLived = LetsEncryptTestHelpers.CreateCertificate(cn, DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(10));
            using var longLived = LetsEncryptTestHelpers.CreateCertificate(cn, DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(200));
            using var cleanup = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            cleanup.Open(OpenFlags.ReadWrite);
            try
            {
                using var store = new X509CertCertificateStore(
                    MsOptions.Create(new X509CertCertificateStoreOptions { AllowInvalidCerts = true, Configured = true, NamedOption = "o" }),
                    NullLogger<X509CertCertificateStore>.Instance);
                Assert.True(store.Configured);
                Assert.Equal("o", store.NamedOption);

                Assert.Null(await store.LoadAsync(cn, string.Empty, CancellationToken.None));

                await store.SaveAsync(shortLived.Export(X509ContentType.Pfx), cn, CancellationToken.None);
                await store.SaveAsync(longLived.Export(X509ContentType.Pfx), cn, CancellationToken.None);

                var loaded = await store.LoadAsync(cn, string.Empty, CancellationToken.None);
                Assert.Equal(longLived.Thumbprint, loaded.Thumbprint);
            }
            finally
            {
                cleanup.Remove(shortLived);
                cleanup.Remove(longLived);
            }
        }

        [Fact]
        public async Task Save_Invalid_Bytes_Throws()
        {
            using var store = new X509CertCertificateStore(
                MsOptions.Create(new X509CertCertificateStoreOptions()),
                NullLogger<X509CertCertificateStore>.Instance);

            await Assert.ThrowsAnyAsync<Exception>(() => store.SaveAsync(new byte[] { 1, 2, 3 }, "x", CancellationToken.None));
        }

        [Fact]
        public void Null_Logger_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new X509CertCertificateStore(MsOptions.Create(new X509CertCertificateStoreOptions()), null));
        }
    }
}
