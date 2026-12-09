using System;
using System.Configuration;
using System.Diagnostics;
using System.Web;
using Reignite.Sitecore.Counters.Collection;

[assembly: PreApplicationStartMethod(typeof(Reignite.Sitecore.Counters.Hooks.SessionStateTimingModule), nameof(Reignite.Sitecore.Counters.Hooks.SessionStateTimingModule.Register))]

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// Times ASP.NET session state acquire and release - the cost of the configured provider
    /// (InProc, SQL or Redis). Sitecore's session providers expose no usable counters, so this measures
    /// the ASP.NET pipeline stages around them.
    /// </summary>
    /// <remarks>
    /// Registered at application pre-start (modules cannot be added after that). Sitecore settings are
    /// not loaded yet at that point, so the off switch is a web.config appSetting:
    /// <c>&lt;add key="Reignite:Sitecore:SessionTiming" value="false" /&gt;</c>.
    /// </remarks>
    public sealed class SessionStateTimingModule : IHttpModule
    {
        internal const string DisableAppSetting = "Reignite:Sitecore:SessionTiming";
        private static readonly object AcquireKey = new object();
        private static readonly object ReleaseKey = new object();
        private static bool _registered;

        public static void Register()
        {
            if (_registered)
            {
                return;
            }

            if (string.Equals(ConfigurationManager.AppSettings[DisableAppSetting], "false", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _registered = true;
            HttpApplication.RegisterModule(typeof(SessionStateTimingModule));
        }

        public void Init(HttpApplication application)
        {
            application.AcquireRequestState += (s, _) => Mark(s, AcquireKey);
            application.PostAcquireRequestState += (s, _) => Measure(s, AcquireKey, Timings.SessionAcquire);
            application.ReleaseRequestState += (s, _) => Mark(s, ReleaseKey);
            application.PostReleaseRequestState += (s, _) => Measure(s, ReleaseKey, Timings.SessionRelease);
        }

        public void Dispose()
        {
        }

        private static void Mark(object sender, object key)
        {
            var context = (sender as HttpApplication)?.Context;
            if (context != null)
            {
                context.Items[key] = Stopwatch.GetTimestamp();
            }
        }

        private static void Measure(object sender, object key, TimingAccumulator into)
        {
            var context = (sender as HttpApplication)?.Context;
            // Only requests that actually use session state: a sessionless request's acquire stage is
            // free and would drag the mean towards zero.
            if (context?.Session == null || !(context.Items[key] is long start))
            {
                return;
            }

            context.Items.Remove(key);
            into.Record((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
        }
    }
}
