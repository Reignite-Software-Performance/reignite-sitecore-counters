using System;
using System.Collections.Generic;
using System.Linq;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Hooks;
using Reignite.Sitecore.Counters.Probes;
using Reignite.Sitecore.Counters.Telemetry;
using Reignite.Sitecore.Counters.Tests.Infrastructure;
using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    /// <summary>
    /// Every name the .NET Framework package publishes is in <see cref="CounterNames.Platform"/>, and
    /// every name in that list is published - with every probe and every opt-in hook active.
    /// </summary>
    [Collection(TimingsCollection.Name)]
    public class CoverageTests
    {
        [Fact]
        public void Probes_publish_exactly_the_platform_list()
        {
            var reader = new FakeCounterReader();
            foreach (var key in typeof(SitecoreCounterKeys).GetFields().Select(f => (string)f.GetRawConstantValue()))
            {
                reader.Values[key] = 0;
            }

            var hooks = new HookState { SolrTimingInstalled = true, XConnectTimingInstalled = true };
            var rendering = new FakeRenderingStatisticsSource();
            rendering.Render("site|Header", 1, 0, 1);
            var queue = new FakeEventQueueSource();
            queue.Backlogs.Add(new EventQueueBacklog("web", 3, queue.UtcNow.AddSeconds(-2)));
            var probes = new IProbe[]
            {
                new SitecoreCountersProbe(reader),
                new CacheSizeProbe(new FakeCacheSizeSource()),
                new RenderingStatisticsProbe(rendering),
                new JobsProbe(new FakeJobStateSource()),
                new EventQueueProbe(queue),
                new SearchIndexProbe(new FakeSearchIndexSource()),
                new TimingsProbe(hooks),
            };
            var sink = new CapturingSink();

            foreach (var probe in probes)
            {
                probe.Collect(sink);
            }

            // Second tick with activity, so rates and means have something to report.
            foreach (var key in reader.Values.Keys.ToList())
            {
                reader.Add(key, 10);
            }

            reader.Add(SitecoreCounterKeys.CacheMisses, 5);
            rendering.RequestCount = 4;
            rendering.RequestTimeMs = 400;
            rendering.Render("site|Header", 4, 2, 40);
            Timings.Publishing.Record(1000);
            Timings.Indexing.Record(50);
            Timings.Rebuild.Record(60000);
            Timings.SearchQuery.Record(12);
            Timings.XConnectRequest.Record(30);
            Timings.SessionAcquire.Record(1);
            Timings.SessionRelease.Record(1);
            foreach (var probe in probes)
            {
                probe.Collect(sink);
            }

            var published = sink.Writes.Select(w => w.Key).Distinct().OrderBy(n => n).ToList();
            Assert.Equal(CounterNames.Platform.OrderBy(n => n).ToList(), published);
        }
    }
}
