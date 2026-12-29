using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bet.Extensions.UnitTest.LetsEncrypt
{
    internal static class LetsEncryptTestHelpers
    {
        public static X509Certificate2 CreateCertificate(string cn, DateTimeOffset notBefore, DateTimeOffset notAfter)
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest($"CN={cn}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return request.CreateSelfSigned(notBefore, notAfter);
        }

        public static byte[] CreatePfx(string cn, string password = "")
        {
            using var cert = CreateCertificate(cn, DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(90));
            return cert.Export(X509ContentType.Pfx, password);
        }

        public static ServiceCollection CreateServices(IDictionary<string, string> settings = null)
        {
            var services = new ServiceCollection();
            var config = new ConfigurationBuilder().AddInMemoryCollection(settings ?? new Dictionary<string, string>()).Build();
            services.AddLogging();
            services.AddSingleton(Moq.Mock.Of<Bet.Extensions.AzureStorage.IStorageBlob<Bet.Extensions.AzureStorage.Options.StorageBlobOptions>>());
            services.AddSingleton<IConfiguration>(config);
            return services;
        }

        public static string NewTempDir()
        {
            var path = Path.Combine(Path.GetTempPath(), "bet-le-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }
    }
}
