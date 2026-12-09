using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Reignite.Sitecore.Counters.Collection;

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// <c>publish:begin</c> / <c>publish:end</c> / <c>publish:fail</c> handlers (wired by the config patch).
    /// A publish is correlated by its <c>Publisher</c> instance (event parameter 0), so concurrent
    /// publishes are timed independently.
    /// </summary>
    public sealed class PublishingEventHandler
    {
        private static readonly ConditionalWeakTable<object, StartTime> Started = new ConditionalWeakTable<object, StartTime>();

        public void OnPublishBegin(object sender, EventArgs args) => Begin(Publisher(args));

        public void OnPublishEnd(object sender, EventArgs args) => End(Publisher(args), failed: false);

        public void OnPublishFail(object sender, EventArgs args) => End(Publisher(args), failed: true);

        internal static void Begin(object? publish)
        {
            if (publish == null)
            {
                return;
            }

            Started.Remove(publish);
            Started.Add(publish, new StartTime(Stopwatch.GetTimestamp()));
        }

        internal static void End(object? publish, bool failed)
        {
            if (publish == null)
            {
                return;
            }

            if (Started.TryGetValue(publish, out var start))
            {
                Started.Remove(publish);
                var elapsedMs = (Stopwatch.GetTimestamp() - start.Timestamp) * 1000d / Stopwatch.Frequency;
                if (failed)
                {
                    Timings.Publishing.RecordFailureOnly();
                }
                else
                {
                    Timings.Publishing.Record(elapsedMs);
                }
            }
            else if (failed)
            {
                Timings.Publishing.RecordFailureOnly();
            }
        }

        private static object? Publisher(EventArgs args) => global::Sitecore.Events.Event.ExtractParameter(args, 0);

        private sealed class StartTime
        {
            public StartTime(long timestamp) => Timestamp = timestamp;

            public long Timestamp { get; }
        }
    }
}
