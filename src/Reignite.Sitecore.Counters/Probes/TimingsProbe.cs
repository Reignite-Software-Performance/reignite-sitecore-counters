using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.Probes
{
    /// <summary>
    /// Drains the event-driven timings (<see cref="Timings"/>) once per tick. Counts are written every
    /// tick (0 when nothing happened); a mean is written only when there was something to average.
    /// Timings whose hook is not installed (the Solr factory and xConnect handler are opt-in) are not
    /// written at all, so a dashboard shows "no data" rather than a misleading 0.
    /// </summary>
    internal sealed class TimingsProbe : IProbe
    {
        private readonly HookState _hooks;

        public TimingsProbe(HookState hooks) => _hooks = hooks;

        public string Name => "timings";

        public void Collect(IMetricSink sink)
        {
            var publishing = Timings.Publishing.Drain();
            sink.Write(CounterNames.Publishing.CompletedCount, publishing.Count);
            sink.Write(CounterNames.Publishing.FailedCount, publishing.Failures);
            WriteMean(sink, CounterNames.Publishing.DurationMs, publishing);

            WriteMean(sink, CounterNames.Search.IndexingMs, Timings.Indexing.Drain());
            WriteMean(sink, CounterNames.Search.RebuildMs, Timings.Rebuild.Drain());

            var search = Timings.SearchQuery.Drain();
            if (_hooks.SolrTimingInstalled)
            {
                sink.Write(CounterNames.Search.QueryCount, search.Count);
                sink.Write(CounterNames.Search.QueryErrorsCount, search.Failures);
                WriteMean(sink, CounterNames.Search.QueryMs, search);
            }

            var xconnect = Timings.XConnectRequest.Drain();
            if (_hooks.XConnectTimingInstalled)
            {
                sink.Write(CounterNames.XConnect.RequestCount, xconnect.Count);
                sink.Write(CounterNames.XConnect.RequestErrorsCount, xconnect.Failures);
                WriteMean(sink, CounterNames.XConnect.RequestMs, xconnect);
            }

            WriteMean(sink, CounterNames.Session.AcquireMs, Timings.SessionAcquire.Drain());
            WriteMean(sink, CounterNames.Session.ReleaseMs, Timings.SessionRelease.Drain());
        }

        private static void WriteMean(IMetricSink sink, string name, TimingSnapshot snapshot)
        {
            if (snapshot.MeanMs is double mean)
            {
                sink.Write(name, mean);
            }
        }
    }

    /// <summary>Which opt-in hooks have been instantiated by Sitecore (set from their constructors).</summary>
    internal sealed class HookState
    {
        public static readonly HookState Current = new HookState();

        public volatile bool SolrTimingInstalled;

        public volatile bool XConnectTimingInstalled;
    }
}
