using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using HttpWebAdapters;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Hooks;
using Reignite.Sitecore.Counters.Probes;
using Reignite.Sitecore.Counters.Tests.Infrastructure;
using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    [Collection(TimingsCollection.Name)]
    public sealed class HookTests : IDisposable
    {
        private readonly CapturingLog _log = new CapturingLog();
        private readonly ILogWriter _original = CountersLog.Writer;

        public HookTests()
        {
            Timings.Publishing.Drain();
            Timings.Indexing.Drain();
            Timings.Rebuild.Drain();
            Timings.SearchQuery.Drain();
            Timings.XConnectRequest.Drain();
            CountersLog.Writer = _log;
        }

        public void Dispose()
        {
            CountersLog.Writer = _original;
        }

        [Fact]
        public void Concurrent_publishes_are_timed_independently()
        {
            object a = new object(), b = new object();
            PublishingEventHandler.Begin(a);
            PublishingEventHandler.Begin(b);
            PublishingEventHandler.End(a, failed: false);
            PublishingEventHandler.End(b, failed: true);
            PublishingEventHandler.End(new object(), failed: true); // fail without a begin still counts

            var snapshot = Timings.Publishing.Drain();
            Assert.Equal(1, snapshot.Count);
            Assert.Equal(2, snapshot.Failures);
        }

        [Fact]
        public void Publishing_Service_begin_with_a_publisher_list_is_not_correlated()
        {
            // SPS raises publish:begin with a List<Publisher> and publish:end with a new Publisher.
            var list = new List<object> { new object() };
            PublishingEventHandler.Begin(list);
            PublishingEventHandler.End(list, failed: false);
            PublishingEventHandler.End(new object(), failed: false);

            var snapshot = Timings.Publishing.Drain();
            Assert.Equal(0, snapshot.Count);
            Assert.Null(snapshot.MeanMs);
        }

        [Fact]
        public void Handler_exceptions_never_reach_Sitecore()
        {
            // Event.ExtractParameter on bare EventArgs throws inside Sitecore; the guard must swallow it.
            var handler = new PublishingEventHandler();
            handler.OnPublishEnd(this, EventArgs.Empty);
            new IndexingEventHandler().OnIndexingEnd(this, EventArgs.Empty);
        }

        [Fact]
        public void Indexing_is_timed_per_index_and_rebuilds_separately()
        {
            IndexingEventHandler.Begin("sitecore_web_index", fullRebuild: true);
            IndexingEventHandler.Begin("sitecore_web_index", fullRebuild: false); // update during a rebuild
            IndexingEventHandler.End("sitecore_master_index", fullRebuild: false); // no begin: ignored
            IndexingEventHandler.End("sitecore_web_index", fullRebuild: false);
            IndexingEventHandler.End("sitecore_web_index", fullRebuild: true);

            Assert.Equal(1, Timings.Indexing.Drain().Count);
            Assert.Equal(1, Timings.Rebuild.Drain().Count);
        }

        [Theory]
        [InlineData("http://solr:8983/solr/sitecore_web_index/select", true)]
        [InlineData("http://solr:8983/solr/sitecore_web_index/select/?q=x", true)]
        [InlineData("http://solr:8983/solr/sitecore_web_index/update", false)]
        [InlineData("http://solr:8983/solr/admin/cores", false)]
        public void Only_select_requests_are_queries(string url, bool query) =>
            Assert.Equal(query, SolrTimingRequestFactory.IsQuery(new Uri(url)));

        [Fact]
        public void Solr_queries_are_timed_and_failures_counted_and_rethrown()
        {
            var inner = new FakeFactory();
            var factory = new SolrTimingRequestFactory { Inner = inner };
            Assert.True(HookState.Current.SolrTimingInstalled);

            factory.Create(new Uri("http://solr/solr/i/select")).GetResponse();
            inner.Throw = true;
            Assert.Throws<WebException>(() => factory.Create(new Uri("http://solr/solr/i/select")).GetResponse());
            Assert.IsNotType<SolrTimingRequestFactory.TimedRequest>(factory.Create(new Uri("http://solr/solr/i/update")));

            var snapshot = Timings.SearchQuery.Drain();
            Assert.Equal(2, snapshot.Count);
            Assert.Equal(1, snapshot.Failures);
        }

        [Fact]
        public void Solr_factory_uses_basic_auth_or_wraps_a_configured_factory()
        {
            Assert.IsType<HttpWebRequestFactory>(new SolrTimingRequestFactory().Inner);
            Assert.IsType<BasicAuthHttpWebRequestFactory>(new SolrTimingRequestFactory { Username = "u", Password = "p" }.Inner);
            Assert.IsType<FakeFactory>(new SolrTimingRequestFactory { InnerFactoryType = typeof(FakeFactory).AssemblyQualifiedName }.Inner);
        }

        [Fact]
        public async Task XConnect_calls_are_timed_from_PreHandle_and_server_errors_counted()
        {
            var handler = new XConnectTimingHandler();
            Assert.True(HookState.Current.XConnectTimingInstalled);

            foreach (var status in new[] { HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.ServiceUnavailable })
            {
                var request = new HttpRequestMessage(HttpMethod.Get, "https://xconnect/odata");
                await handler.PreHandle(request);
                // The duration Sitecore passes is ignored (it is mis-scaled on some hosts).
                await handler.PostHandle(new HttpResponseMessage(status) { RequestMessage = request }, TimeSpan.FromDays(1));
            }

            await handler.PostHandle(null!, null);
            await handler.PostHandle(new HttpResponseMessage(HttpStatusCode.OK), null); // no PreHandle: ignored

            var snapshot = Timings.XConnectRequest.Drain();
            Assert.Equal(3, snapshot.Count);
            Assert.Equal(1, snapshot.Failures);
            Assert.True(snapshot.MeanMs < 1000);
        }

        [Theory]
        [InlineData(HttpStatusCode.NotFound, false)]
        [InlineData(HttpStatusCode.Conflict, false)]
        [InlineData(HttpStatusCode.RequestTimeout, true)]
        [InlineData((HttpStatusCode)429, true)]
        [InlineData(HttpStatusCode.InternalServerError, true)]
        public void XConnect_errors_are_server_side_failures(HttpStatusCode status, bool error) =>
            Assert.Equal(error, XConnectTimingHandler.IsError(status));

        public sealed class FakeFactory : IHttpWebRequestFactory
        {
            public bool Throw { get; set; }

            public IHttpWebRequest Create(Uri url) => new FakeRequest(this, url);

            private sealed class FakeRequest : IHttpWebRequest
            {
                private readonly FakeFactory _owner;

                public FakeRequest(FakeFactory owner, Uri url)
                {
                    _owner = owner;
                    RequestUri = url;
                }

                public IHttpWebResponse GetResponse() => _owner.Throw ? throw new WebException("down") : (IHttpWebResponse)null!;

                public HttpWebRequestMethod Method { get; set; } = null!;
                public bool AllowAutoRedirect { get; set; }
                public bool AllowWriteStreamBuffering { get; set; }
                public bool HaveResponse => false;
                public bool KeepAlive { get; set; }
                public bool Pipelined { get; set; }
                public bool PreAuthenticate { get; set; }
                public bool UnsafeAuthenticatedConnectionSharing { get; set; }
                public bool SendChunked { get; set; }
                public DecompressionMethods AutomaticDecompression { get; set; }
                public int MaximumResponseHeadersLength { get; set; }
                public X509CertificateCollection ClientCertificates { get; set; } = null!;
                public CookieContainer CookieContainer { get; set; } = null!;
                public Uri RequestUri { get; }
                public long ContentLength { get; set; }
                public int Timeout { get; set; }
                public int ReadWriteTimeout { get; set; }
                public Uri Address => RequestUri;
                public ServicePoint ServicePoint => null!;
                public int MaximumAutomaticRedirections { get; set; }
                public ICredentials Credentials { get; set; } = null!;
                public bool UseDefaultCredentials { get; set; }
                public string ConnectionGroupName { get; set; } = null!;
                public WebHeaderCollection Headers { get; set; } = null!;
                public IWebProxy Proxy { get; set; } = null!;
                public Version ProtocolVersion { get; set; } = null!;
                public string ContentType { get; set; } = null!;
                public string MediaType { get; set; } = null!;
                public string TransferEncoding { get; set; } = null!;
                public string Connection { get; set; } = null!;
                public string Accept { get; set; } = null!;
                public string Referer { get; set; } = null!;
                public string UserAgent { get; set; } = null!;
                public string Expect { get; set; } = null!;
                public DateTime IfModifiedSince { get; set; }
                public Stream GetRequestStream() => Stream.Null;
                public void Abort() { }
                public void AddRange(int from, int to) { }
                public void AddRange(int range) { }
                public void AddRange(string rangeSpecifier, int from, int to) { }
                public void AddRange(string rangeSpecifier, int range) { }
                public IAsyncResult BeginGetResponse(AsyncCallback callback, object state) => null!;
                public IHttpWebResponse EndGetResponse(IAsyncResult result) => null!;
                public IAsyncResult BeginGetRequestStream(AsyncCallback callback, object state) => null!;
                public Stream EndGetRequestStream(IAsyncResult result) => Stream.Null;
            }
        }
    }
}
