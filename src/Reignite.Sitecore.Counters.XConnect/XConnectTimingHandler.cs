using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Probes;

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// Times every xConnect client call (Sitecore 10.2+). Enabled with the web.config appSetting
    /// <c>&lt;add key="CommonWebApiClient:SendRequestHandler" value="Reignite.Sitecore.Counters.Hooks.XConnectTimingHandler, Reignite.Sitecore.Counters.XConnect" /&gt;</c>.
    /// Sitecore has exactly one slot for it: if the site already has a handler there, do not enable this.
    /// </summary>
    /// <remarks>
    /// Times the call itself from <see cref="PreHandle"/> to <see cref="PostHandle"/> rather than using
    /// the duration Sitecore passes, which is built from Stopwatch ticks as if they were TimeSpan ticks
    /// and is wrong by Stopwatch.Frequency / 10^7 on hosts whose timer is not 10 MHz.
    /// <para>Sitecore calls PostHandle only when a response came back: timeouts, refused connections and
    /// TLS failures never reach it, so <c>xconnect-request-errors-count</c> counts server errors
    /// (5xx, 408, 429), not transport failures. A 404 is a normal xConnect answer (contact not found)
    /// and is not an error.</para>
    /// </remarks>
    public sealed class XConnectTimingHandler : global::Sitecore.Xdb.Common.Web.ISendRequestHandler
    {
        private const string StartKey = "Reignite.Sitecore.Counters.XConnect.Start";
        private static readonly Task Completed = Task.FromResult(0);
        private static int _logged;

        public XConnectTimingHandler() => HookState.Current.XConnectTimingInstalled = true;

        public Task PreHandle(HttpRequestMessage request)
        {
            HookGuard.Run("xconnect-timing", ref _logged, () =>
            {
                if (request != null)
                {
                    request.Properties[StartKey] = Stopwatch.GetTimestamp();
                }
            });
            return Completed;
        }

        public Task PostHandle(HttpResponseMessage response, TimeSpan? duration)
        {
            HookGuard.Run("xconnect-timing", ref _logged, () => Record(response));
            return Completed;
        }

        internal static void Record(HttpResponseMessage? response)
        {
            if (response?.RequestMessage == null
                || !response.RequestMessage.Properties.TryGetValue(StartKey, out var value)
                || !(value is long start))
            {
                return;
            }

            response.RequestMessage.Properties.Remove(StartKey);
            Timings.XConnectRequest.Record((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency, IsError(response.StatusCode));
        }

        internal static bool IsError(HttpStatusCode status)
        {
            var code = (int)status;
            return code >= 500 || code == 408 || code == 429;
        }
    }
}
