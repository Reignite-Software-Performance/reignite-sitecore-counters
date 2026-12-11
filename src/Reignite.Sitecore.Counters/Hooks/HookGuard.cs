using System;
using System.Threading;
using Reignite.Sitecore.Counters.Collection;

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// Runs a hook body so that nothing it throws reaches Sitecore. That matters: Sitecore collects
    /// event-handler exceptions and rethrows them, so a throw in a <c>publish:end</c> handler would turn
    /// a successful publish into a failed one. The first failure per hook is logged; the rest are not.
    /// </summary>
    internal static class HookGuard
    {
        public static void Run(string hook, ref int logged, Action body)
        {
            try
            {
                body();
            }
            catch (Exception ex)
            {
                if (Interlocked.Exchange(ref logged, 1) == 0)
                {
                    CountersLog.Warn("hook '" + hook + "' failed and was skipped; further failures of this hook are not logged.", ex);
                }
            }
        }
    }
}
