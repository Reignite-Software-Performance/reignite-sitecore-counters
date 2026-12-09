using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using Reignite.Sitecore.Counters.Collection;

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// <c>indexing:start</c> / <c>indexing:end</c> handlers. Correlated by index name (event parameter 0):
    /// an index runs one indexing operation at a time.
    /// </summary>
    public sealed class IndexingEventHandler
    {
        private static readonly ConcurrentDictionary<string, long> Started = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        public void OnIndexingStart(object sender, EventArgs args) => Begin(IndexName(args));

        public void OnIndexingEnd(object sender, EventArgs args) => End(IndexName(args));

        internal static void Begin(string? index)
        {
            if (index != null)
            {
                Started[index] = Stopwatch.GetTimestamp();
            }
        }

        internal static void End(string? index)
        {
            if (index != null && Started.TryRemove(index, out var start))
            {
                Timings.Indexing.Record((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
            }
        }

        private static string? IndexName(EventArgs args) => global::Sitecore.Events.Event.ExtractParameter(args, 0) as string;
    }
}
