using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Azure;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.ResourceManager;

using Bet.Extensions.LetsEncrypt;
using Bet.Extensions.LetsEncrypt.AcmeChallenges;
using Bet.Extensions.LetsEncrypt.Order;

using DnsClient;
using DnsClient.Protocol;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.LetsEncrypt
{
    public class AzureDnsAndAppServiceTests
    {
        private const string Zone = "example.com";
        private const string ZonesUrl = "/subscriptions/00000000-0000-0000-0000-000000000001/providers/Microsoft.Network/dnsZones";
        private static readonly AzureAuthenticationOptions Options = new AzureAuthenticationOptions { SubscriptionId = "00000000-0000-0000-0000-000000000001", TenantId = "tenant" };

        [Fact]
        public void Factory_Does_Not_Mutate_Injected_ArmClientOptions()
        {
            var injected = new ArmClientOptions();
            var factory = new AzureArmClientFactory(new FakeCredential(), injected);

            var china = factory.Create(new AzureAuthenticationOptions { AzureCloudInstance = "AzureChina", SubscriptionId = "00000000-0000-0000-0000-000000000001" });
            var publicCloud = factory.Create(new AzureAuthenticationOptions { AzureCloudInstance = "AzurePublic", SubscriptionId = "00000000-0000-0000-0000-000000000001" });

            Assert.Null(injected.Environment);
            Assert.NotSame(china, publicCloud);
        }

        [Fact]
        public void Factory_Reuses_One_Default_Credential_Per_Factory()
        {
            var factory = new CountingFactory();
            var auth = new AzureAuthenticationOptions { SubscriptionId = "00000000-0000-0000-0000-000000000001" };

            factory.Create(auth);
            factory.Create(auth);

            Assert.Equal(1, factory.Created);
        }

        [Fact]
        public void Cloud_Override_Copy_Keeps_Retry_Settings()
        {
            var injected = new ArmClientOptions();
            injected.Retry.MaxRetries = 7;
            injected.Retry.Delay = TimeSpan.FromSeconds(3);
            var factory = new AzureArmClientFactory(new FakeCredential(), injected);

            var copy = factory.ResolveClientOptions(ArmEnvironment.AzureChina);

            Assert.NotSame(injected, copy);
            Assert.Equal(7, copy.Retry.MaxRetries);
            Assert.Equal(TimeSpan.FromSeconds(3), copy.Retry.Delay);
        }

        [Fact]
        public void Factory_Keys_Default_Credential_By_Tenant()
        {
            var factory = new CountingFactory();
            string Sub() => "00000000-0000-0000-0000-000000000001";

            factory.Create(new AzureAuthenticationOptions { SubscriptionId = Sub(), TenantId = "tenant-a" });
            factory.Create(new AzureAuthenticationOptions { SubscriptionId = Sub(), TenantId = "tenant-b" });
            Assert.Equal(2, factory.Created);

            factory.Create(new AzureAuthenticationOptions { SubscriptionId = Sub(), TenantId = "tenant-a" });
            Assert.Equal(2, factory.Created);
        }

        [Fact]
        public async Task Injected_Policy_Runs_When_No_Cloud_Override_Is_Needed()
        {
            var policy = new CountingPolicy();
            var handler = new RecordingHandler(_ => NotFound());
            var injected = new ArmClientOptions { Transport = new HttpClientTransport(new HttpClient(handler)) };
            injected.AddPolicy(policy, HttpPipelinePosition.PerCall);
            var factory = new AzureArmClientFactory(new FakeCredential(), injected);

            var client = factory.Create(new AzureAuthenticationOptions { AzureCloudInstance = "AzurePublic", SubscriptionId = "00000000-0000-0000-0000-000000000001" });
            try
            {
                await client.GetDefaultSubscriptionAsync();
            }
            catch (RequestFailedException)
            {
            }

            Assert.True(policy.Count > 0);
        }

        [Fact]
        public async Task ListZoneNames_Calls_Subscription_Zones_With_Bearer_Token()
        {
            var handler = new RecordingHandler(r => Json(ZoneList()));
            var client = CreateDns(handler);

            var names = await client.ListZoneNamesAsync(Options);

            Assert.Equal(new[] { Zone, "sub.example.com" }, names);
            var request = Assert.Single(handler.Requests);
            Assert.Equal("management.azure.com", request.Uri.Host);
            Assert.Equal(ZonesUrl, request.Uri.AbsolutePath, ignoreCase: true);
            Assert.Equal("Bearer fake-token", request.Authorization);
        }

        [Theory]
        [InlineData("AzureChina", "management.chinacloudapi.cn")]
        [InlineData("AzureUSGovernment", "management.usgovcloudapi.net")]
        [InlineData("AzurePublic", "management.azure.com")]
        public async Task ListZoneNames_Uses_Configured_Cloud(string cloud, string host)
        {
            var handler = new RecordingHandler(r => Json(ZoneList()));
            var client = CreateDns(handler);

            await client.ListZoneNamesAsync(new AzureAuthenticationOptions { SubscriptionId = "00000000-0000-0000-0000-000000000001", AzureCloudInstance = cloud });

            Assert.Equal(host, handler.Requests[0].Uri.Host);
        }

        [Fact]
        public void Unknown_Cloud_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => AzureArmClientFactory.GetEnvironment("Mars"));
        }

        [Fact]
        public async Task Upsert_New_Record_Puts_Txt_With_Token_Ttl_And_InstanceId()
        {
            var handler = new RecordingHandler(r => r.Method == "GET" && r.Uri.AbsolutePath.EndsWith("/dnsZones", StringComparison.OrdinalIgnoreCase)
                ? Json(ZoneList())
                : r.Method == "GET" ? NotFound() : Json(TxtRecord("inst-1", "tok-1")));
            var client = CreateDns(handler);

            await client.UpsertTxtRecordAsync(Options, Zone, "_acme-challenge", "inst-1", "tok-1");

            var put = Assert.Single(handler.Requests, x => x.Method == "PUT");
            Assert.EndsWith("/dnsZones/example.com/TXT/_acme-challenge", put.Uri.AbsolutePath, StringComparison.OrdinalIgnoreCase);
            using var body = JsonDocument.Parse(put.Body);
            var props = body.RootElement.GetProperty("properties");
            Assert.Equal(3600, props.GetProperty("TTL").GetInt32());
            Assert.Equal("inst-1", props.GetProperty("metadata").GetProperty("InstanceId").GetString());
            var values = props.GetProperty("TXTRecords").EnumerateArray().Select(x => x.GetProperty("value")[0].GetString()).ToArray();
            Assert.Equal(new[] { "tok-1" }, values);
        }

        [Fact]
        public async Task Upsert_Existing_Record_Same_Instance_Appends_Token()
        {
            var handler = UpsertHandler(TxtRecord("inst-1", "old-token"));
            var client = CreateDns(handler);

            await client.UpsertTxtRecordAsync(Options, Zone, "_acme-challenge", "inst-1", "new-token");

            var values = PutValues(handler);
            Assert.Equal(new[] { "old-token", "new-token" }, values);
        }

        [Fact]
        public async Task Upsert_Existing_Record_Other_Instance_Replaces_Tokens()
        {
            var handler = UpsertHandler(TxtRecord("other", "old-token"));
            var client = CreateDns(handler);

            await client.UpsertTxtRecordAsync(Options, Zone, "_acme-challenge", "inst-1", "new-token");

            Assert.Equal(new[] { "new-token" }, PutValues(handler));
        }

        [Fact]
        public async Task Upsert_Unknown_Zone_Throws()
        {
            var handler = new RecordingHandler(r => Json(ZoneList()));
            var client = CreateDns(handler);

            await Assert.ThrowsAsync<InvalidOperationException>(() => client.UpsertTxtRecordAsync(Options, "missing.org", "_acme-challenge", "i", "t"));
            Assert.DoesNotContain(handler.Requests, x => x.Method == "PUT");
        }

        [Fact]
        public async Task Binder_Uploads_Certificate_And_Binds_Sni_With_Thumbprint()
        {
            var handler = new RecordingHandler(r =>
            {
                if (r.Method == "GET")
                {
                    return Json("{\"id\":\"/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/rg/providers/Microsoft.Web/sites/app\",\"name\":\"app\",\"type\":\"Microsoft.Web/sites\",\"location\":\"westus\",\"properties\":{}}");
                }

                return r.Uri.AbsolutePath.Contains("/certificates/", StringComparison.OrdinalIgnoreCase)
                    ? Json("{\"id\":\"/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/rg/providers/Microsoft.Web/certificates/c\",\"name\":\"c\",\"type\":\"Microsoft.Web/certificates\",\"location\":\"westus\",\"properties\":{\"thumbprint\":\"ABC123\"}}")
                    : Json("{\"id\":\"/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/rg/providers/Microsoft.Web/sites/app/hostNameBindings/www.example.com\",\"name\":\"app/www.example.com\",\"type\":\"Microsoft.Web/sites/hostNameBindings\",\"properties\":{}}");
            });
            var binder = new ArmAppServiceCertificateBinder(Factory(handler));

            await binder.BindAsync(Options, "rg", "app", "www.example.com", new byte[] { 1, 2, 3 }, "pw");

            var certPut = Assert.Single(handler.Requests, x => x.Method == "PUT" && x.Uri.AbsolutePath.Contains("/certificates/", StringComparison.OrdinalIgnoreCase));
            using var certBody = JsonDocument.Parse(certPut.Body);
            var certProps = certBody.RootElement.GetProperty("properties");
            Assert.Equal("pw", certProps.GetProperty("password").GetString());
            Assert.Equal(Convert.ToBase64String(new byte[] { 1, 2, 3 }), certProps.GetProperty("pfxBlob").GetString());
            Assert.Equal("westus", certBody.RootElement.GetProperty("location").GetString());

            var bindPut = Assert.Single(handler.Requests, x => x.Method == "PUT" && x.Uri.AbsolutePath.Contains("/hostNameBindings/", StringComparison.OrdinalIgnoreCase));
            Assert.EndsWith("/sites/app/hostNameBindings/www.example.com", bindPut.Uri.AbsolutePath, StringComparison.OrdinalIgnoreCase);
            using var bindBody = JsonDocument.Parse(bindPut.Body);
            var bindProps = bindBody.RootElement.GetProperty("properties");
            Assert.Equal("SniEnabled", bindProps.GetProperty("sslState").GetString());
            Assert.Equal("ABC123", bindProps.GetProperty("thumbprint").GetString());
        }

        [Fact]
        public async Task Binder_Guards_Arguments()
        {
            var binder = new ArmAppServiceCertificateBinder(Factory(new RecordingHandler(r => Json("{}"))));

            await Assert.ThrowsAsync<ArgumentNullException>(() => binder.BindAsync(null, "rg", "app", "h", new byte[1], "p"));
            await Assert.ThrowsAsync<ArgumentException>(() => binder.BindAsync(Options, " ", "app", "h", new byte[1], "p"));
            await Assert.ThrowsAsync<ArgumentException>(() => binder.BindAsync(Options, "rg", string.Empty, "h", new byte[1], "p"));
            await Assert.ThrowsAsync<ArgumentException>(() => binder.BindAsync(Options, "rg", "app", null, new byte[1], "p"));
            await Assert.ThrowsAsync<ArgumentNullException>(() => binder.BindAsync(Options, "rg", "app", "h", null, "p"));
        }

        [Fact]
        public async Task Challenge_Picks_Longest_Zone_And_Writes_Relative_Record()
        {
            var dns = new Mock<IAzureDnsClient>();
            dns.Setup(x => x.ListZoneNamesAsync(It.IsAny<AzureAuthenticationOptions>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { "example.com", "sub.example.com" });
            var challenge = CreateChallenge(dns.Object, Resolver("tok"));

            await challenge.DnsAuthorizationAsync("n", "inst", new AcmeChallengeResponse { Domain = "*.a.sub.example.com", Token = "tok" });

            dns.Verify(x => x.UpsertTxtRecordAsync(Options, "sub.example.com", "_acme-challenge.a", "inst", "tok", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Challenge_Without_Matching_Zone_Throws_And_Does_Not_Write()
        {
            var dns = new Mock<IAzureDnsClient>();
            dns.Setup(x => x.ListZoneNamesAsync(It.IsAny<AzureAuthenticationOptions>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { "example.com" });
            var challenge = CreateChallenge(dns.Object, Resolver("tok"));

            await Assert.ThrowsAsync<InvalidOperationException>(() => challenge.DnsAuthorizationAsync("n", "i", new AcmeChallengeResponse { Domain = "a.other.org", Token = "t" }));
            dns.Verify(x => x.UpsertTxtRecordAsync(It.IsAny<AzureAuthenticationOptions>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Challenge_Throws_When_Txt_Never_Resolves()
        {
            var dns = new Mock<IAzureDnsClient>();
            dns.Setup(x => x.ListZoneNamesAsync(It.IsAny<AzureAuthenticationOptions>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { "example.com" });
            var challenge = CreateChallenge(dns.Object, Resolver(null));

            var ex = await Assert.ThrowsAsync<LetsEncryptException>(() => challenge.DnsAuthorizationAsync("n", "i", new AcmeChallengeResponse { Domain = "a.example.com", Token = "t" }));
            Assert.Contains("did not resolve", ex.Message);
        }

        [Fact]
        public async Task Challenge_Throws_When_Txt_Value_Wrong()
        {
            var dns = new Mock<IAzureDnsClient>();
            dns.Setup(x => x.ListZoneNamesAsync(It.IsAny<AzureAuthenticationOptions>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { "example.com" });
            var challenge = CreateChallenge(dns.Object, Resolver("other"));

            var ex = await Assert.ThrowsAsync<LetsEncryptException>(() => challenge.DnsAuthorizationAsync("n", "i", new AcmeChallengeResponse { Domain = "a.example.com", Token = "t" }));
            Assert.Contains("not correct", ex.Message);
        }

        [Fact]
        public async Task Precondition_Fails_For_Missing_Zone_And_Passes_For_Present()
        {
            var dns = new Mock<IAzureDnsClient>();
            dns.Setup(x => x.ListZoneNamesAsync(It.IsAny<AzureAuthenticationOptions>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { "example.com" });
            var challenge = CreateChallenge(dns.Object, Resolver("t"));

            await challenge.DnsPreconditionAsync("n", new[] { "a.example.com" });
            await Assert.ThrowsAsync<InvalidOperationException>(() => challenge.DnsPreconditionAsync("n", new[] { "a.example.com", "b.other.org" }));
            await Assert.ThrowsAsync<ArgumentNullException>(() => challenge.DnsPreconditionAsync("n", null));
        }

        [Fact]
        public async Task Challenge_Honors_Cancellation()
        {
            var dns = new Mock<IAzureDnsClient>();
            dns.Setup(x => x.ListZoneNamesAsync(It.IsAny<AzureAuthenticationOptions>(), It.IsAny<CancellationToken>()))
                .Returns<AzureAuthenticationOptions, CancellationToken>((o, ct) => Task.FromCanceled<IReadOnlyList<string>>(ct));
            var challenge = CreateChallenge(dns.Object, Resolver("t"));
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => challenge.DnsPreconditionAsync("n", new[] { "a.example.com" }, cts.Token));
        }

        [Fact]
        public void Challenge_Ctor_Null_Guards()
        {
            var monitor = Mock.Of<IOptionsMonitor<AzureAuthenticationOptions>>();
            var logger = NullLogger<AzureDnsChallenge>.Instance;
            var lookup = Mock.Of<ILookupClient>();
            var dns = Mock.Of<IAzureDnsClient>();

            Assert.Throws<ArgumentNullException>(() => new AzureDnsChallenge(null, monitor, dns, logger));
            Assert.Throws<ArgumentNullException>(() => new AzureDnsChallenge(lookup, null, dns, logger));
            Assert.Throws<ArgumentNullException>(() => new AzureDnsChallenge(lookup, monitor, null, logger));
            Assert.Throws<ArgumentNullException>(() => new AzureDnsChallenge(lookup, monitor, dns, null));
            Assert.Throws<ArgumentNullException>(() => new ArmDnsClient(null));
            Assert.Throws<ArgumentNullException>(() => new ArmAppServiceCertificateBinder(null));
        }

        private static AzureDnsChallenge CreateChallenge(IAzureDnsClient dns, ILookupClient lookup)
        {
            var monitor = new Mock<IOptionsMonitor<AzureAuthenticationOptions>>();
            monitor.Setup(x => x.Get("n")).Returns(Options);
            return new AzureDnsChallenge(lookup, monitor.Object, dns, NullLogger<AzureDnsChallenge>.Instance) { RetryDelay = TimeSpan.Zero };
        }

        private static ILookupClient Resolver(string? txt)
        {
            var response = new Mock<IDnsQueryResponse>();
            response.Setup(x => x.Answers).Returns(txt == null
                ? new DnsResourceRecord[0]
                : new DnsResourceRecord[] { new TxtRecord(new ResourceRecordInfo("x", ResourceRecordType.TXT, QueryClass.IN, 60, 0), new[] { txt }, new[] { txt }) });
            var lookup = new Mock<ILookupClient>();
            lookup.Setup(x => x.QueryAsync(It.IsAny<string>(), QueryType.TXT, It.IsAny<QueryClass>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(response.Object);
            return lookup.Object;
        }

        private static string[] PutValues(RecordingHandler handler)
        {
            var put = Assert.Single(handler.Requests, x => x.Method == "PUT");
            using var body = JsonDocument.Parse(put.Body);
            return body.RootElement.GetProperty("properties").GetProperty("TXTRecords").EnumerateArray()
                .Select(x => x.GetProperty("value")[0].GetString()).ToArray();
        }

        private static RecordingHandler UpsertHandler(string existing) =>
            new RecordingHandler(r => r.Method == "PUT"
                ? Json(existing)
                : r.Uri.AbsolutePath.EndsWith("/dnsZones", StringComparison.OrdinalIgnoreCase) ? Json(ZoneList()) : Json(existing));

        private static ArmDnsClient CreateDns(RecordingHandler handler) => new ArmDnsClient(Factory(handler));

        private static AzureArmClientFactory Factory(RecordingHandler handler) =>
            new AzureArmClientFactory(new FakeCredential(), new ArmClientOptions { Transport = new HttpClientTransport(new HttpClient(handler)) });

        private static string ZoneList() =>
            "{\"value\":[" + ZoneJson("example.com") + "," + ZoneJson("sub.example.com") + "]}";

        private static string ZoneJson(string name) =>
            $"{{\"id\":\"/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/rg/providers/Microsoft.Network/dnszones/{name}\",\"name\":\"{name}\",\"type\":\"Microsoft.Network/dnszones\",\"location\":\"global\",\"properties\":{{\"zoneType\":\"Public\"}}}}";

        private static string TxtRecord(string instance, string token) =>
            $"{{\"id\":\"/subscriptions/00000000-0000-0000-0000-000000000001/resourceGroups/rg/providers/Microsoft.Network/dnszones/example.com/TXT/_acme-challenge\",\"name\":\"_acme-challenge\",\"type\":\"Microsoft.Network/dnszones/TXT\",\"properties\":{{\"metadata\":{{\"InstanceId\":\"{instance}\"}},\"TTL\":3600,\"TXTRecords\":[{{\"value\":[\"{token}\"]}}]}}}}";

        private static HttpResponseMessage Json(string json) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        private static HttpResponseMessage NotFound() =>
            new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"error\":{\"code\":\"NotFound\",\"message\":\"nf\"}}", Encoding.UTF8, "application/json") };

        private sealed class CountingPolicy : HttpPipelineSynchronousPolicy
        {
            public int Count { get; private set; }

            public override void OnSendingRequest(HttpMessage message) => Count++;
        }

        private sealed class CountingFactory : AzureArmClientFactory
        {
            public int Created { get; private set; }

            internal override TokenCredential CreateDefaultCredential(AzureAuthenticationOptions options)
            {
                Created++;
                return new FakeCredential();
            }
        }

        private sealed class FakeCredential : TokenCredential
        {
            public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
                new AccessToken("fake-token", DateTimeOffset.UtcNow.AddHours(1));

            public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
                new ValueTask<AccessToken>(GetToken(requestContext, cancellationToken));
        }

        private sealed class Recorded
        {
            public string Method { get; set; } = string.Empty;

            public Uri Uri { get; set; } = null!;

            public string Body { get; set; } = string.Empty;

            public string? Authorization { get; set; }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly Func<Recorded, HttpResponseMessage> _respond;

            public RecordingHandler(Func<Recorded, HttpResponseMessage> respond) => _respond = respond;

            public List<Recorded> Requests { get; } = new List<Recorded>();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var recorded = new Recorded
                {
                    Method = request.Method.Method,
                    Uri = request.RequestUri!,
                    Body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(),
                    Authorization = request.Headers.Authorization?.ToString(),
                };
                lock (Requests)
                {
                    Requests.Add(recorded);
                }

                return _respond(recorded);
            }
        }
    }
}
