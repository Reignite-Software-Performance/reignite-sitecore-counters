using System;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Probes;
using Reignite.Sitecore.Counters.Telemetry;
using Reignite.Sitecore.Counters.Tests.Infrastructure;
using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    public class ProbeTests
    {
        [Fact]
        public void Cumulative_delta_baselines_then_diffs_and_survives_a_reset()
        {
            var delta = new CumulativeDelta();
            Assert.Equal(0, delta.Next(1000));
            Assert.Equal(50, delta.Next(1050));
            Assert.Equal(7, delta.Next(7));
        }

        [Fact]
        public void Sitecore_counters_become_deltas_and_hit_rates()
        {
            var reader = new FakeCounterReader();
            reader.Values[SitecoreCounterKeys.CacheHits] = 1000;
            reader.Values[SitecoreCounterKeys.CacheMisses] = 1000;
            reader.Values[SitecoreCounterKeys.HtmlCacheHits] = 0;
            var probe = new SitecoreCountersProbe(reader);
            var sink = new CapturingSink();

            probe.Collect(sink);
            Assert.Equal(0, sink.Last(CounterNames.Cache.HitsCount));
            Assert.False(sink.Has(CounterNames.Cache.HitRate)); // no lookups this tick: no rate, not 0 %

            sink.Clear();
            reader.Add(SitecoreCounterKeys.CacheHits, 90);
            reader.Add(SitecoreCounterKeys.CacheMisses, 10);
            probe.Collect(sink);

            Assert.Equal(90, sink.Last(CounterNames.Cache.HitsCount));
            Assert.Equal(10, sink.Last(CounterNames.Cache.MissesCount));
            Assert.Equal(90, sink.Last(CounterNames.Cache.HitRate));
            Assert.False(sink.Has(CounterNames.Rendering.CacheHitRate)); // from Statistics, not PresentationCount
            Assert.False(sink.Has(CounterNames.Cache.HtmlHitRate));
        }

        [Fact]
        public void Errors_include_fatals()
        {
            var reader = new FakeCounterReader();
            reader.Values[SitecoreCounterKeys.LoggingErrorsLogged] = 0;
            reader.Values[SitecoreCounterKeys.LoggingFatalsLogged] = 0;
            var probe = new SitecoreCountersProbe(reader);
            var sink = new CapturingSink();
            probe.Collect(sink);
            reader.Add(SitecoreCounterKeys.LoggingErrorsLogged, 3);
            reader.Add(SitecoreCounterKeys.LoggingFatalsLogged, 1);
            probe.Collect(sink);
            Assert.Equal(4, sink.Last(CounterNames.Logging.ErrorsCount));
        }

        [Fact]
        public void Cache_size_sums_and_counts_caches_at_95_percent()
        {
            var source = new FakeCacheSizeSource();
            source.Caches.Add(new CacheSize("a", 95, 100));
            source.Caches.Add(new CacheSize("b", 94, 100));
            source.Caches.Add(new CacheSize("unbounded", 500, 0));
            var sink = new CapturingSink();
            new CacheSizeProbe(source).Collect(sink);
            Assert.Equal(689, sink.Last(CounterNames.Cache.SizeBytes));
            Assert.Equal(1, sink.Last(CounterNames.Cache.FullCount));
        }

        [Fact]
        public void Requests_count_and_mean_time_are_this_ticks()
        {
            var source = new FakeRenderingStatisticsSource { RequestCount = 10, RequestTimeMs = 1000 };
            var probe = new RenderingStatisticsProbe(source);
            var sink = new CapturingSink();
            probe.Collect(sink);
            Assert.False(sink.Has(CounterNames.Rendering.RequestMs));
            Assert.False(sink.Has(CounterNames.Rendering.RequestsCount));

            source.RequestCount = 14;
            source.RequestTimeMs = 1200;
            probe.Collect(sink);
            Assert.Equal(4, sink.Last(CounterNames.Rendering.RequestsCount));
            Assert.Equal(50, sink.Last(CounterNames.Rendering.RequestMs));

            sink.Clear();
            probe.Collect(sink); // idle tick: a count of 0, no mean
            Assert.Equal(0, sink.Last(CounterNames.Rendering.RequestsCount));
            Assert.False(sink.Has(CounterNames.Rendering.RequestMs));
        }

        [Fact]
        public void Renderings_count_cache_rate_and_slowest_come_from_per_rendering_deltas()
        {
            // The MVC case: PresentationCount stays 0 there, Statistics does not.
            var source = new FakeRenderingStatisticsSource();
            source.Render("site|Header", 100, 90, 1000);
            source.Render("site|Search", 10, 0, 5000);
            var probe = new RenderingStatisticsProbe(source);
            var sink = new CapturingSink();
            probe.Collect(sink); // baseline: lifetime totals are not this tick
            Assert.False(sink.Has(CounterNames.Rendering.RenderingsCount));

            source.Render("site|Header", 10, 8, 50);   // 5 ms each
            source.Render("site|Search", 2, 0, 1600);  // 800 ms each this tick
            source.Render("site|Footer", 8, 2, 16);    // new rendering: its whole count is this tick
            probe.Collect(sink);

            Assert.Equal(20, sink.Last(CounterNames.Rendering.RenderingsCount));
            Assert.Equal(50, sink.Last(CounterNames.Rendering.CacheHitRate));
            Assert.Equal(800, sink.Last(CounterNames.Rendering.SlowestMs));
        }

        [Fact]
        public void A_statistics_clear_is_a_reset_not_a_negative_delta()
        {
            var source = new FakeRenderingStatisticsSource();
            source.Render("site|Header", 100, 0, 1000);
            var probe = new RenderingStatisticsProbe(source);
            var sink = new CapturingSink();
            probe.Collect(sink);
            source.Render("site|Other", 1, 0, 1);
            probe.Collect(sink);

            source.Renderings.Clear(); // Statistics.CleanupRenderingStatisticsInterval
            source.Render("site|Header", 3, 3, 30);
            source.Render("site|Other", 1, 0, 1);
            sink.Clear();
            probe.Collect(sink);

            Assert.Equal(3, sink.Last(CounterNames.Rendering.RenderingsCount));
            Assert.Equal(100, sink.Last(CounterNames.Rendering.CacheHitRate));
        }

        [Fact]
        public void Jobs_counts_running_and_queued()
        {
            var source = new FakeJobStateSource();
            source.States.AddRange(new[] { "Running", "Running", "Queued", "Initializing", "Finished" });
            var sink = new CapturingSink();
            new JobsProbe(source).Collect(sink);
            Assert.Equal(2, sink.Last(CounterNames.Jobs.RunningCount));
            Assert.Equal(2, sink.Last(CounterNames.Jobs.QueuedCount));
        }

        [Fact]
        public void Event_queue_sums_backlog_and_takes_the_worst_lag()
        {
            var source = new FakeEventQueueSource();
            source.Backlogs.Add(new EventQueueBacklog("core", 2, source.UtcNow.AddSeconds(-1)));
            source.Backlogs.Add(new EventQueueBacklog("web", 40, source.UtcNow.AddSeconds(-30)));
            source.Backlogs.Add(new EventQueueBacklog("master", 0, null));
            var sink = new CapturingSink();
            new EventQueueProbe(source).Collect(sink);
            Assert.Equal(42, sink.Last(CounterNames.EventQueue.BacklogCount));
            Assert.Equal(30000, sink.Last(CounterNames.EventQueue.LagMs));
        }

        [Fact]
        public void Event_queue_writes_nothing_when_no_database_was_measurable()
        {
            var sink = new CapturingSink();
            new EventQueueProbe(new FakeEventQueueSource()).Collect(sink);
            Assert.Empty(sink.Writes);
        }

        [Fact]
        public void Timing_snapshot_has_no_mean_when_empty()
        {
            var accumulator = new TimingAccumulator();
            Assert.Null(accumulator.Drain().MeanMs);
            accumulator.Record(10);
            accumulator.Record(30, failed: true);
            var snapshot = accumulator.Drain();
            Assert.Equal(2, snapshot.Count);
            Assert.Equal(1, snapshot.Failures);
            Assert.Equal(20, snapshot.MeanMs);
            Assert.Equal(0, accumulator.Drain().Count);
        }
    }
}
