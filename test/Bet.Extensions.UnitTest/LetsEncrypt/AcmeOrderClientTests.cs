#pragma warning disable SA1202 // helpers precede tests for readability
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.LetsEncrypt;
using Bet.Extensions.LetsEncrypt.Account;
using Bet.Extensions.LetsEncrypt.Order;
using Bet.Extensions.LetsEncrypt.Order.Stores;

using Certes;
using Certes.Acme;
using Certes.Acme.Resource;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.LetsEncrypt
{
    public class AcmeOrderClientTests
    {
        private readonly IKey _accountKey = KeyFactory.NewKey(Certes.KeyAlgorithm.ES256);
        private readonly Mock<IAcmeContext> _acme = new Mock<IAcmeContext>();
        private readonly Mock<IAcmeContextClientFactory> _factory = new Mock<IAcmeContextClientFactory>();
        private readonly ServiceProvider _sp;
        private readonly IAcmeOrderClient _client;

        public AcmeOrderClientTests()
        {
            var settings = new Dictionary<string, string>
            {
                { "LetsEncrypt:AcmeAccount:Domains:0", "a.example.com" },
                { "LetsEncrypt:AcmeOrder:ValidationDelay", "0" },
                { "LetsEncrypt:AcmeOrder:ValidationRetry", "1" },
            };
            var services = LetsEncryptTestHelpers.CreateServices(settings);
            _acme.SetupGet(x => x.AccountKey).Returns(_accountKey);
            _factory.Setup(x => x.GetContext("n", It.IsAny<CancellationToken>())).ReturnsAsync(_acme.Object);
            services.AddSingleton(_factory.Object);
            services.AddLetsEncryptClient("n")
                .ConfigureAcmeAccountWithFileStore(rootPath: "/unused")
                .ConfigureAcmeOrderWithInMemoryStore()
                .ConfigureCertificateWithFileStore(rootPath: "/unused");
            _sp = services.BuildServiceProvider();
            _client = _sp.GetRequiredService<IAcmeOrderClient>();
        }

        private static string Pem(X509Certificate2 c) => "-----BEGIN CERTIFICATE-----\n" + Convert.ToBase64String(c.RawData, Base64FormattingOptions.InsertLineBreaks) + "\n-----END CERTIFICATE-----";

        private static Mock<IChallengeContext> Challenge(string type, string token, string authz, ChallengeStatus status)
        {
            var m = new Mock<IChallengeContext>();
            m.SetupGet(x => x.Type).Returns(type);
            m.SetupGet(x => x.Token).Returns(token);
            m.SetupGet(x => x.KeyAuthz).Returns(authz);
            var res = new Challenge { Status = status, Type = type };
            m.Setup(x => x.Validate()).ReturnsAsync(res);
            m.Setup(x => x.Resource()).ReturnsAsync(res);
            return m;
        }

        private Mock<IOrderContext> SetupOrder()
        {
            var order = new Mock<IOrderContext>();
            order.Setup(x => x.Authorizations()).ReturnsAsync(new[] { Mock.Of<IAuthorizationContext>() });
            _acme.Setup(x => x.NewOrder(It.IsAny<IList<string>>())).ReturnsAsync(order.Object);
            return order;
        }

        [Fact]
        public async Task StartOrder_Http01_Saves_Challenge_In_Store()
        {
            SetupOrder();
            var ch = Challenge(ChallengeTypes.Http01, "tok", "tok.authz", ChallengeStatus.Pending);

            var started = await _client.StartOrderAsync("n", _ => Task.FromResult(ch.Object), CancellationToken.None);

            var response = Assert.Single(started.Challenges);
            Assert.Equal("tok", response.Token);
            Assert.Equal("tok.authz", response.Response);
            Assert.Equal("a.example.com", response.Domain);
            Assert.Single(started.ChallengeContexts);
            _acme.Verify(x => x.NewOrder(It.Is<IList<string>>(d => d.Single() == "a.example.com")), Times.Once);
            var store = _sp.GetServices<IAcmeChallengeStore>().OfType<InMemoryChallengeStore>().First();
            var saved = await store.LoadAsync<AcmeChallengeResponse>("tok", CancellationToken.None);
            Assert.Equal("tok.authz", saved.Response);
        }

        [Fact]
        public async Task StartOrder_Dns01_Uses_DnsTxt_Token_And_Skips_Null_Challenges()
        {
            var order = new Mock<IOrderContext>();
            order.Setup(x => x.Authorizations()).ReturnsAsync(new[] { Mock.Of<IAuthorizationContext>(), Mock.Of<IAuthorizationContext>() });
            _acme.Setup(x => x.NewOrder(It.IsAny<IList<string>>())).ReturnsAsync(order.Object);
            var ch = Challenge(ChallengeTypes.Dns01, "tok", "authz", ChallengeStatus.Pending);
            var calls = 0;

            var started = await _client.StartOrderAsync(
                "n",
                _ => Task.FromResult(calls++ == 0 ? ch.Object : null),
                CancellationToken.None);

            var response = Assert.Single(started.Challenges);
            Assert.Equal(_accountKey.DnsTxt("tok"), response.Token);
        }

        [Fact]
        public async Task CompleteOrder_Valid_Challenge_Returns_Pfx_And_Deletes_Challenge()
        {
            var order = SetupOrder();
            var issuer = LetsEncryptTestHelpers.CreateCertificate("issuer.example.com", DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(30));
            var csrBytes = default(byte[]);
            var valid = new Certes.Acme.Resource.Order { Status = OrderStatus.Valid, Identifiers = new[] { new Identifier { Type = IdentifierType.Dns, Value = "a.example.com" } } };
            order.Setup(x => x.Finalize(It.IsAny<byte[]>())).Callback<byte[]>(b => csrBytes = b).ReturnsAsync(valid);
            order.SetupSequence(x => x.Resource())
                .ReturnsAsync(new Certes.Acme.Resource.Order { Status = OrderStatus.Ready, Identifiers = new[] { new Identifier { Type = IdentifierType.Dns, Value = "a.example.com" } } })
                .ReturnsAsync(valid);
            order.Setup(x => x.Download(It.IsAny<string>())).ReturnsAsync(() =>
            {
                // Certes 4 verifies that the leaf certificate matches the generated private key, so sign the CSR public key.
                var csr = System.Security.Cryptography.X509Certificates.CertificateRequest.LoadSigningRequest(
                    csrBytes!,
                    System.Security.Cryptography.HashAlgorithmName.SHA256,
                    System.Security.Cryptography.X509Certificates.CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions);
                var leafRequest = new System.Security.Cryptography.X509Certificates.CertificateRequest(csr.SubjectName, csr.PublicKey, System.Security.Cryptography.HashAlgorithmName.SHA256);
                using var leafCert = leafRequest.Create(
                    issuer.SubjectName,
                    System.Security.Cryptography.X509Certificates.X509SignatureGenerator.CreateForRSA(issuer.GetRSAPrivateKey() !, System.Security.Cryptography.RSASignaturePadding.Pkcs1),
                    DateTimeOffset.Now.AddDays(-1),
                    DateTimeOffset.Now.AddDays(29),
                    Guid.NewGuid().ToByteArray());
                var leaf = leafCert;
                return new CertificateChain(Pem(leaf) + "\n" + Pem(issuer));
            });
            var ch = Challenge(ChallengeTypes.Http01, "tok", "authz", ChallengeStatus.Valid);
            var started = await _client.StartOrderAsync("n", _ => Task.FromResult(ch.Object), CancellationToken.None);
            var store = _sp.GetServices<IAcmeChallengeStore>().OfType<InMemoryChallengeStore>().First();
            Assert.NotNull(await store.LoadAsync<AcmeChallengeResponse>("tok", CancellationToken.None));

            var pfx = await _client.CompleteOrderAsync("n", started, CancellationToken.None);

            Assert.NotEmpty(pfx);
            order.Verify(x => x.Finalize(It.Is<byte[]>(b => b.Length > 0)), Times.Once);
            Assert.Null(await store.LoadAsync<AcmeChallengeResponse>("tok", CancellationToken.None));
            ch.Verify(x => x.Resource(), Times.Never);
        }

        [Fact]
        public async Task CompleteOrder_Invalid_Challenge_Throws_LetsEncryptException()
        {
            SetupOrder();
            var ch = Challenge(ChallengeTypes.Dns01, "tok", "authz", ChallengeStatus.Invalid);
            var started = await _client.StartOrderAsync("n", _ => Task.FromResult(ch.Object), CancellationToken.None);

            var ex = await Assert.ThrowsAsync<LetsEncryptException>(() => _client.CompleteOrderAsync("n", started, CancellationToken.None));

            Assert.Contains("invalid", ex.Message);
            Assert.IsType<AggregateException>(ex.InnerException);
            ch.Verify(x => x.Resource(), Times.Once);
        }

        [Fact]
        public async Task StartOrder_Without_Challenge_Store_Throws()
        {
            var services = LetsEncryptTestHelpers.CreateServices();
            services.AddSingleton(_factory.Object);
            services.AddLetsEncryptClient("n");
            using var sp = services.BuildServiceProvider();
            var client = sp.GetRequiredService<IAcmeOrderClient>();

            await Assert.ThrowsAsync<NullReferenceException>(() => client.StartOrderAsync("n", _ => Task.FromResult<IChallengeContext>(null), CancellationToken.None));
            var started = new AcmeStartedOrder(new AcmeChallengeResponse[0], Mock.Of<IOrderContext>(), new IChallengeContext[0]);
            await Assert.ThrowsAsync<NullReferenceException>(() => client.CompleteOrderAsync("n", started, CancellationToken.None));
        }

        [Fact]
        public void Ctor_Null_Args_Throw()
        {
            var am = Mock.Of<IOptionsMonitor<AcmeAccountOptions>>();
            var om = Mock.Of<IOptionsMonitor<AcmeOrderOptions>>();
            var cm = Mock.Of<IOptionsMonitor<Bet.Extensions.LetsEncrypt.Certificates.CertificateOptions>>();
            var log = NullLogger<AcmeOrderClient>.Instance;
            Assert.Throws<ArgumentNullException>(() => new AcmeOrderClient(null, am, om, cm, log));
            Assert.Throws<ArgumentNullException>(() => new AcmeOrderClient(_factory.Object, null, om, cm, log));
            Assert.Throws<ArgumentNullException>(() => new AcmeOrderClient(_factory.Object, am, null, cm, log));
            Assert.Throws<ArgumentNullException>(() => new AcmeOrderClient(_factory.Object, am, om, cm, null));
        }

        [Fact]
        public void AcmeOrderOptions_Defaults()
        {
            var o = new AcmeOrderOptions();
            Assert.Equal(Bet.Extensions.LetsEncrypt.Order.KeyAlgorithm.ES256, o.KeyAlgorithm);
            Assert.Equal(2, o.ValidationDelay);
            Assert.Equal(60, o.ValidationRetry);
            Assert.Null(o.CertificateSigningRequest);
        }
    }
}
