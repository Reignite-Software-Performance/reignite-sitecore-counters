using System;
using System.Diagnostics;

namespace Reignite.Sitecore.Counters.Collection
{
    /// <summary>
    /// Logging seam. Production writes to the Sitecore log; tests replace <see cref="Writer"/>.
    /// Every skip and every failure is logged: a counter that silently reports nothing is the failure
    /// mode these packages exist to prevent.
    /// </summary>
    internal static class CountersLog
    {
        private const string Prefix = "[Reignite.Sitecore.Counters] ";

        public static ILogWriter Writer { get; set; } = new SitecoreLogWriter();

        public static void Info(string message) => Writer.Info(Prefix + message);

        public static void Warn(string message, Exception? exception = null) => Writer.Warn(Prefix + message, exception);
    }

    internal interface ILogWriter
    {
        void Info(string message);

        void Warn(string message, Exception? exception);
    }

    /// <summary>
    /// Writes to the Sitecore log. Logging is called from inside the hooks' guards, so it must not
    /// throw itself: if Sitecore's log is unavailable (very early startup, a broken log4net config) the
    /// entry goes to <see cref="Trace"/> instead, with the reason, rather than escaping into Sitecore.
    /// </summary>
    internal sealed class SitecoreLogWriter : ILogWriter
    {
        public void Info(string message)
        {
            try
            {
                global::Sitecore.Diagnostics.Log.Info(message, typeof(CountersLog));
            }
            catch (Exception logFailure)
            {
                Trace.TraceInformation(message + " (Sitecore log unavailable: " + logFailure.Message + ")");
            }
        }

        public void Warn(string message, Exception? exception)
        {
            try
            {
                if (exception is null)
                {
                    global::Sitecore.Diagnostics.Log.Warn(message, typeof(CountersLog));
                }
                else
                {
                    global::Sitecore.Diagnostics.Log.Warn(message, exception, typeof(CountersLog));
                }
            }
            catch (Exception logFailure)
            {
                Trace.TraceWarning(message + " " + exception + " (Sitecore log unavailable: " + logFailure.Message + ")");
            }
        }
    }
}
