using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using HttpWebAdapters;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Probes;

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// Times Solr queries (requests to a <c>/select</c> handler) by standing in for SolrNet's request
    /// factory. Installed by this package's config patch, which sets
    /// <c>contentSearch/indexConfigurations/solrHttpWebRequestFactory</c> (Sitecore 9.3+, SolrNet 1.0.x).
    /// </summary>
    /// <remarks>
    /// Setting that factory REPLACES the one Sitecore would otherwise use, including its basic-auth
    /// handling for a <c>user:password@</c> Solr address. So: set <see cref="Username"/> /
    /// <see cref="Password"/> for basic auth, or <see cref="InnerFactoryType"/> to wrap a factory the
    /// site already configures. Sitecore 9.0 - 9.2 use SolrNet 0.4, whose adapters differ; there this
    /// type fails to load and Sitecore logs it - do not install this package on those versions.
    /// </remarks>
    public sealed class SolrTimingRequestFactory : IHttpWebRequestFactory
    {
        private IHttpWebRequestFactory? _inner;

        public SolrTimingRequestFactory() => HookState.Current.SolrTimingInstalled = true;

        /// <summary>Optional Solr basic-auth user (set from the config patch).</summary>
        public string? Username { get; set; }

        /// <summary>Optional Solr basic-auth password (set from the config patch).</summary>
        public string? Password { get; set; }

        /// <summary>
        /// Optional assembly-qualified type name of an <see cref="IHttpWebRequestFactory"/> to wrap -
        /// the factory the site configured before this package replaced it. Needs a parameterless
        /// constructor.
        /// </summary>
        public string? InnerFactoryType { get; set; }

        internal IHttpWebRequestFactory Inner
        {
            get => _inner ??= CreateInner();
            set => _inner = value;
        }

        private IHttpWebRequestFactory CreateInner()
        {
            if (!string.IsNullOrEmpty(InnerFactoryType))
            {
                var type = Type.GetType(InnerFactoryType, throwOnError: true)!;
                return (IHttpWebRequestFactory)Activator.CreateInstance(type);
            }

            return string.IsNullOrEmpty(Username)
                ? new HttpWebRequestFactory()
                : (IHttpWebRequestFactory)new BasicAuthHttpWebRequestFactory(Username, Password);
        }

        public IHttpWebRequest Create(Uri url)
        {
            var request = Inner.Create(url);
            return IsQuery(url) ? new TimedRequest(request) : request;
        }

        internal static bool IsQuery(Uri url) =>
            url.AbsolutePath.EndsWith("/select", StringComparison.OrdinalIgnoreCase)
            || url.AbsolutePath.IndexOf("/select/", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Forwards everything; times GetResponse / EndGetResponse (time to response headers).</summary>
        internal sealed class TimedRequest : IHttpWebRequest
        {
            private readonly IHttpWebRequest _inner;
            private long _asyncStart;

            public TimedRequest(IHttpWebRequest inner) => _inner = inner;

            public IHttpWebResponse GetResponse()
            {
                var start = Stopwatch.GetTimestamp();
                try
                {
                    var response = _inner.GetResponse();
                    Timings.SearchQuery.Record(Elapsed(start));
                    return response;
                }
                catch
                {
                    Timings.SearchQuery.Record(Elapsed(start), failed: true);
                    throw;
                }
            }

            public IAsyncResult BeginGetResponse(AsyncCallback callback, object state)
            {
                _asyncStart = Stopwatch.GetTimestamp();
                return _inner.BeginGetResponse(callback, state);
            }

            public IHttpWebResponse EndGetResponse(IAsyncResult result)
            {
                try
                {
                    var response = _inner.EndGetResponse(result);
                    Timings.SearchQuery.Record(Elapsed(_asyncStart));
                    return response;
                }
                catch
                {
                    Timings.SearchQuery.Record(Elapsed(_asyncStart), failed: true);
                    throw;
                }
            }

            private static double Elapsed(long start) => (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;

            public HttpWebRequestMethod Method { get => _inner.Method; set => _inner.Method = value; }
            public bool AllowAutoRedirect { get => _inner.AllowAutoRedirect; set => _inner.AllowAutoRedirect = value; }
            public bool AllowWriteStreamBuffering { get => _inner.AllowWriteStreamBuffering; set => _inner.AllowWriteStreamBuffering = value; }
            public bool HaveResponse => _inner.HaveResponse;
            public bool KeepAlive { get => _inner.KeepAlive; set => _inner.KeepAlive = value; }
            public bool Pipelined { get => _inner.Pipelined; set => _inner.Pipelined = value; }
            public bool PreAuthenticate { get => _inner.PreAuthenticate; set => _inner.PreAuthenticate = value; }
            public bool UnsafeAuthenticatedConnectionSharing { get => _inner.UnsafeAuthenticatedConnectionSharing; set => _inner.UnsafeAuthenticatedConnectionSharing = value; }
            public bool SendChunked { get => _inner.SendChunked; set => _inner.SendChunked = value; }
            public DecompressionMethods AutomaticDecompression { get => _inner.AutomaticDecompression; set => _inner.AutomaticDecompression = value; }
            public int MaximumResponseHeadersLength { get => _inner.MaximumResponseHeadersLength; set => _inner.MaximumResponseHeadersLength = value; }
            public X509CertificateCollection ClientCertificates { get => _inner.ClientCertificates; set => _inner.ClientCertificates = value; }
            public CookieContainer CookieContainer { get => _inner.CookieContainer; set => _inner.CookieContainer = value; }
            public Uri RequestUri => _inner.RequestUri;
            public long ContentLength { get => _inner.ContentLength; set => _inner.ContentLength = value; }
            public int Timeout { get => _inner.Timeout; set => _inner.Timeout = value; }
            public int ReadWriteTimeout { get => _inner.ReadWriteTimeout; set => _inner.ReadWriteTimeout = value; }
            public Uri Address => _inner.Address;
            public ServicePoint ServicePoint => _inner.ServicePoint;
            public int MaximumAutomaticRedirections { get => _inner.MaximumAutomaticRedirections; set => _inner.MaximumAutomaticRedirections = value; }
            public ICredentials Credentials { get => _inner.Credentials; set => _inner.Credentials = value; }
            public bool UseDefaultCredentials { get => _inner.UseDefaultCredentials; set => _inner.UseDefaultCredentials = value; }
            public string ConnectionGroupName { get => _inner.ConnectionGroupName; set => _inner.ConnectionGroupName = value; }
            public WebHeaderCollection Headers { get => _inner.Headers; set => _inner.Headers = value; }
            public IWebProxy Proxy { get => _inner.Proxy; set => _inner.Proxy = value; }
            public Version ProtocolVersion { get => _inner.ProtocolVersion; set => _inner.ProtocolVersion = value; }
            public string ContentType { get => _inner.ContentType; set => _inner.ContentType = value; }
            public string MediaType { get => _inner.MediaType; set => _inner.MediaType = value; }
            public string TransferEncoding { get => _inner.TransferEncoding; set => _inner.TransferEncoding = value; }
            public string Connection { get => _inner.Connection; set => _inner.Connection = value; }
            public string Accept { get => _inner.Accept; set => _inner.Accept = value; }
            public string Referer { get => _inner.Referer; set => _inner.Referer = value; }
            public string UserAgent { get => _inner.UserAgent; set => _inner.UserAgent = value; }
            public string Expect { get => _inner.Expect; set => _inner.Expect = value; }
            public DateTime IfModifiedSince { get => _inner.IfModifiedSince; set => _inner.IfModifiedSince = value; }
            public Stream GetRequestStream() => _inner.GetRequestStream();
            public void Abort() => _inner.Abort();
            public void AddRange(int from, int to) => _inner.AddRange(from, to);
            public void AddRange(int range) => _inner.AddRange(range);
            public void AddRange(string rangeSpecifier, int from, int to) => _inner.AddRange(rangeSpecifier, from, to);
            public void AddRange(string rangeSpecifier, int range) => _inner.AddRange(rangeSpecifier, range);
            public IAsyncResult BeginGetRequestStream(AsyncCallback callback, object state) => _inner.BeginGetRequestStream(callback, state);
            public Stream EndGetRequestStream(IAsyncResult result) => _inner.EndGetRequestStream(result);
        }
    }
}
