using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using HttpWebAdapters;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Hooks;
using Reignite.Sitecore.Counters.Probes;
using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    [Collection(TimingsCollection.Name)]
    public class HookTests
    {
        public HookTests()
        {
            Timings.Publishing.Drain();
            Timings.Indexing.Drain();
            Timings.SearchQuery.Drain();
            Timings.XConnectRequest.Drain();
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
        public void Indexing_is_timed_per_index()
        {
            IndexingEventHandler.Begin("sitecore_web_index");
            IndexingEventHandler.End("sitecore_master_index"); // no begin: ignored
            IndexingEventHandler.End("sitecore_web_index");
            Assert.Equal(1, Timings.Indexing.Drain().Count);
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
        public void Solr_factory_uses_basic_auth_when_configured()
        {
            Assert.IsType<HttpWebRequestFactory>(new SolrTimingRequestFactory().Inner);
            Assert.IsType<BasicAuthHttpWebRequestFactory>(new SolrTimingRequestFactory { Username = "u", Password = "p" }.Inner);
        }

        [Fact]
        public void XConnect_calls_are_timed_and_non_success_counted_as_errors()
        {
            var handler = new XConnectTimingHandler();
            Assert.True(HookState.Current.XConnectTimingInstalled);
            handler.PostHandle(new HttpResponseMessage(HttpStatusCode.OK), TimeSpan.FromMilliseconds(20)).Wait();
            handler.PostHandle(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable), TimeSpan.FromMilliseconds(40)).Wait();
            handler.PostHandle(null!, null).Wait();

            var snapshot = Timings.XConnectRequest.Drain();
            Assert.Equal(2, snapshot.Count);
            Assert.Equal(2, snapshot.Failures);
            Assert.Equal(30, snapshot.MeanMs);
        }

        private sealed class FakeFactory : IHttpWebRequestFactory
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
