using System;
using System.Collections;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using Reignite.Sitecore.Counters.Collection;

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// <c>publish:begin</c> / <c>publish:end</c> / <c>publish:fail</c> handlers (wired by the config patch).
    /// </summary>
    /// <remarks>
    /// Classic publishing raises begin and end with the same <c>Publisher</c> as parameter 0, so a
    /// publish is correlated by that instance and concurrent publishes are timed independently.
    /// Sitecore Publishing Service raises begin with a list of publishers (one per target) and end with
    /// a different, newly created publisher, so nothing correlates: there the duration and completed
    /// count are not measured (logged once) and only failures are counted. Nothing thrown here reaches
    /// Sitecore (<see cref="HookGuard"/>).
    /// </remarks>
    public sealed class PublishingEventHandler
    {
        private static readonly ConditionalWeakTable<object, StartTime> Started = new ConditionalWeakTable<object, StartTime>();
        private static int _beginLogged;
        private static int _endLogged;
        private static int _failLogged;
        private static int _publishingServiceLogged;

        public void OnPublishBegin(object sender, EventArgs args) => HookGuard.Run("publish:begin", ref _beginLogged, () => Begin(Publisher(args)));

        public void OnPublishEnd(object sender, EventArgs args) => HookGuard.Run("publish:end", ref _endLogged, () => End(Publisher(args), failed: false));

        public void OnPublishFail(object sender, EventArgs args) => HookGuard.Run("publish:fail", ref _failLogged, () => End(Publisher(args), failed: true));

        internal static void Begin(object? publish)
        {
            if (publish == null)
            {
                return;
            }

            if (publish is IEnumerable)
            {
                if (Interlocked.Exchange(ref _publishingServiceLogged, 1) == 0)
                {
                    CountersLog.Info("Sitecore Publishing Service detected: publish begin and end cannot be correlated, so publishing-duration-ms and publishing-completed-count are not measured. publishing-failed-count still is.");
                }

                return;
            }

            Started.Remove(publish);
            Started.Add(publish, new StartTime(Stopwatch.GetTimestamp()));
        }

        internal static void End(object? publish, bool failed)
        {
            if (publish != null && Started.TryGetValue(publish, out var start))
            {
                Started.Remove(publish);
                if (!failed)
                {
                    Timings.Publishing.Record((Stopwatch.GetTimestamp() - start.Timestamp) * 1000d / Stopwatch.Frequency);
                    return;
                }
            }

            if (failed)
            {
                Timings.Publishing.RecordFailureOnly();
            }
        }

        // Event.ExtractParameter asserts when the event has no parameters (custom code raising
        // publish:end bare); the guard swallows that.
        private static object? Publisher(EventArgs args) => global::Sitecore.Events.Event.ExtractParameter(args, 0);

        private sealed class StartTime
        {
            public StartTime(long timestamp) => Timestamp = timestamp;

            public long Timestamp { get; }
        }
    }
}
