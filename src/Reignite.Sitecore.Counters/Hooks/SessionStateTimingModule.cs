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
    /// (InProc, SQL or Redis), including its lock waits.
    /// </summary>
    /// <remarks>
    /// A module added with <c>RegisterModule</c> runs AFTER the web.config modules within each stage, so
    /// marking at AcquireRequestState would start the clock after ASP.NET's SessionStateModule had
    /// already acquired the session (verified, System.Web <c>HttpApplication</c> / <c>SessionStateModule</c>).
    /// The window is therefore PostMapRequestHandler -> PostAcquireRequestState (acquire) and
    /// PostRequestHandlerExecute -> PostReleaseRequestState (release). Each window also contains any
    /// other module's handler for that stage; session state dominates it on a session-enabled request.
    /// Whether the request had a session is recorded at acquire, because SessionStateModule removes
    /// the session from the context before PostReleaseRequestState.
    /// <para>Registered at application pre-start (modules cannot be added later). Sitecore settings are
    /// not loaded then, so the off switch is a web.config appSetting:
    /// <c>&lt;add key="Reignite:Sitecore:SessionTiming" value="false" /&gt;</c>.</para>
    /// </remarks>
    public sealed class SessionStateTimingModule : IHttpModule
    {
        internal const string DisableAppSetting = "Reignite:Sitecore:SessionTiming";
        private static readonly object AcquireKey = new object();
        private static readonly object ReleaseKey = new object();
        private static readonly object HadSessionKey = new object();
        private static bool _registered;
        private static int _logged;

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
            application.PostMapRequestHandler += (s, _) => Guard(() => Mark(s, AcquireKey));
            application.PostAcquireRequestState += (s, _) => Guard(() => AcquireDone(s));
            application.PostRequestHandlerExecute += (s, _) => Guard(() => Mark(s, ReleaseKey));
            application.PostReleaseRequestState += (s, _) => Guard(() => ReleaseDone(s));
        }

        public void Dispose()
        {
        }

        private static void Guard(Action body) => HookGuard.Run("session-timing", ref _logged, body);

        private static void Mark(object sender, object key)
        {
            var context = (sender as HttpApplication)?.Context;
            if (context != null)
            {
                context.Items[key] = Stopwatch.GetTimestamp();
            }
        }

        private static void AcquireDone(object sender)
        {
            var context = (sender as HttpApplication)?.Context;
            if (context == null || !(context.Items[AcquireKey] is long start))
            {
                return;
            }

            context.Items.Remove(AcquireKey);
            // Only requests that use session state: a sessionless request's acquire is free and
            // would drag the mean towards zero.
            if (context.Session == null)
            {
                return;
            }

            context.Items[HadSessionKey] = true;
            Timings.SessionAcquire.Record(Elapsed(start));
        }

        private static void ReleaseDone(object sender)
        {
            var context = (sender as HttpApplication)?.Context;
            if (context == null || !(context.Items[HadSessionKey] is bool) || !(context.Items[ReleaseKey] is long start))
            {
                return;
            }

            context.Items.Remove(ReleaseKey);
            Timings.SessionRelease.Record(Elapsed(start));
        }

        private static double Elapsed(long start) => (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
    }
}
