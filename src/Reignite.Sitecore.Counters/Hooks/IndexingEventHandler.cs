using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using Reignite.Sitecore.Counters.Collection;

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// <c>indexing:start</c> / <c>indexing:end</c> handlers. Parameter 0 is the index name, parameter 1
    /// whether it is a full rebuild (verified, ContentSearch 10.4 <c>EventHub</c>).
    /// </summary>
    /// <remarks>
    /// Keyed by (index, full rebuild): incremental updates keep running during a rebuild
    /// (SwitchOnRebuild), and keyed by name alone an update's start and end would overwrite and remove
    /// the rebuild's start. Rebuilds and updates are separate counters - an hour-long rebuild averaged
    /// with millisecond updates means nothing.
    /// </remarks>
    public sealed class IndexingEventHandler
    {
        private static readonly ConcurrentDictionary<string, long> Started = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private static int _startLogged;
        private static int _endLogged;

        public void OnIndexingStart(object sender, EventArgs args) =>
            HookGuard.Run("indexing:start", ref _startLogged, () => Begin(Parameter(args, 0) as string, Parameter(args, 1) as bool? ?? false));

        public void OnIndexingEnd(object sender, EventArgs args) =>
            HookGuard.Run("indexing:end", ref _endLogged, () => End(Parameter(args, 0) as string, Parameter(args, 1) as bool? ?? false));

        internal static void Begin(string? index, bool fullRebuild)
        {
            if (index != null)
            {
                Started[Key(index, fullRebuild)] = Stopwatch.GetTimestamp();
            }
        }

        internal static void End(string? index, bool fullRebuild)
        {
            if (index != null && Started.TryRemove(Key(index, fullRebuild), out var start))
            {
                var elapsedMs = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
                (fullRebuild ? Timings.Rebuild : Timings.Indexing).Record(elapsedMs);
            }
        }

        private static string Key(string index, bool fullRebuild) => (fullRebuild ? "rebuild|" : "update|") + index;

        private static object? Parameter(EventArgs args, int index)
        {
            var parameters = (args as global::Sitecore.Events.SitecoreEventArgs)?.Parameters;
            return parameters != null && parameters.Length > index ? parameters[index] : null;
        }
    }
}
