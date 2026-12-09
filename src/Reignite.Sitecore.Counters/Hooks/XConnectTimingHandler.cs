using System;
using System.Net.Http;
using System.Threading.Tasks;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Probes;

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// Times every xConnect client call (Sitecore 10.2+). OPT-IN, because Sitecore has exactly one slot
    /// for it: the web.config appSetting
    /// <c>&lt;add key="CommonWebApiClient:SendRequestHandler" value="Reignite.Sitecore.Counters.Hooks.XConnectTimingHandler, Reignite.Sitecore.Counters" /&gt;</c>.
    /// If the site already has a handler there, this would replace it - do not enable it then.
    /// On Sitecore before 10.2 the setting is ignored and this type is never loaded.
    /// </summary>
    public sealed class XConnectTimingHandler : global::Sitecore.Xdb.Common.Web.ISendRequestHandler
    {
        public XConnectTimingHandler() => HookState.Current.XConnectTimingInstalled = true;

        public Task PreHandle(HttpRequestMessage request) => Completed;

        public Task PostHandle(HttpResponseMessage response, TimeSpan? duration)
        {
            var failed = response == null || !response.IsSuccessStatusCode;
            if (duration.HasValue)
            {
                Timings.XConnectRequest.Record(duration.Value.TotalMilliseconds, failed);
            }
            else if (failed)
            {
                Timings.XConnectRequest.RecordFailureOnly();
            }

            return Completed;
        }

        private static readonly Task Completed = Task.FromResult(0);
    }
}
