using System;
using System.Collections.Generic;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Configuration;
using Reignite.Sitecore.Counters.Probes;

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// <c>initialize</c> pipeline processor (added by the package's config patch). Builds the probes and
    /// starts the collectors. The <c>initialize</c> processor signature, <c>Process(PipelineArgs)</c>, is
    /// the same on every Sitecore version, which is why this - and not <c>IServicesConfigurator</c>,
    /// whose Microsoft.Extensions.DependencyInjection version changes from 1.0 to 7.0 across 9.0 - 10.4
    /// - is the entry point.
    /// </summary>
    /// <remarks>
    /// Two collectors: the in-memory probes every <see cref="CountersSettings.Interval"/>, and the
    /// event-queue probe (SQL) on its own slower timer, so a slow or unreachable database can never
    /// stall the cache, rendering and timing counters - which is exactly when they matter.
    /// </remarks>
    public sealed class StartCollector
    {
        private static readonly object Gate = new object();
        private static readonly List<MetricCollector> Collectors = new List<MetricCollector>();

        public void Process(global::Sitecore.Pipelines.PipelineArgs args)
        {
            try
            {
                Start(CountersSettings.FromSitecore(), BuildFastProbes, BuildEventQueueProbes);
            }
            catch (Exception ex)
            {
                // Never take the site down: a counters package that breaks startup is worse than none.
                CountersLog.Warn("could not start; no counters will be published.", ex);
            }
        }

        internal static IReadOnlyList<MetricCollector> Start(
            CountersSettings settings,
            Func<CountersSettings, IReadOnlyList<IProbe>> fastProbes,
            Func<CountersSettings, IReadOnlyList<IProbe>> eventQueueProbes)
        {
            if (!settings.Enabled)
            {
                CountersLog.Info("disabled by setting " + CountersSettings.EnabledSetting + "; nothing will be published.");
                return Array.Empty<MetricCollector>();
            }

            lock (Gate)
            {
                if (Collectors.Count > 0)
                {
                    return Collectors.ToArray();
                }

                StartOne(fastProbes(settings), settings.Interval);
                StartOne(eventQueueProbes(settings), settings.EventQueueInterval);
                return Collectors.ToArray();
            }
        }

        internal static void StopForTests()
        {
            lock (Gate)
            {
                foreach (var collector in Collectors)
                {
                    collector.Dispose();
                }

                Collectors.Clear();
            }
        }

        private static void StartOne(IReadOnlyList<IProbe> probes, TimeSpan interval)
        {
            if (probes.Count == 0)
            {
                return;
            }

            var collector = new MetricCollector(probes, EventSourceMetricSink.Instance);
            collector.Start(interval);
            Collectors.Add(collector);
        }

        /// <summary>
        /// Each probe is constructed separately so one whose Sitecore type is missing (for example
        /// ContentSearch on a server without it) is skipped and logged without losing the others.
        /// </summary>
        private static IReadOnlyList<IProbe> BuildFastProbes(CountersSettings settings)
        {
            var probes = new List<IProbe>();
            Add(probes, "sitecore-counters", () => new SitecoreCountersProbe(new SitecoreCumulativeCounterReader()));
            Add(probes, "cache-size", () => new CacheSizeProbe(new SitecoreCacheSizeSource()));
            Add(probes, "rendering-statistics", () => new RenderingStatisticsProbe(new SitecoreRenderingStatisticsSource()));
            Add(probes, "jobs", () => new JobsProbe(new SitecoreJobStateSource()));
            Add(probes, "search-indexes", CreateSearchProbe);
            Add(probes, "timings", () => new TimingsProbe(HookState.Current));
            return probes;
        }

        private static IReadOnlyList<IProbe> BuildEventQueueProbes(CountersSettings settings)
        {
            var probes = new List<IProbe>();
            if (settings.EventQueueDatabases.Count == 0)
            {
                CountersLog.Info("event queue backlog is not measured: " + CountersSettings.EventQueueDatabasesSetting + " is empty.");
                return probes;
            }

            Add(probes, "eventqueue", () => new EventQueueProbe(new SitecoreEventQueueBacklogSource(settings.EventQueueDatabases)));
            return probes;
        }

        // Separate method: the JIT resolves Sitecore.ContentSearch only when this runs, so a server
        // without the ContentSearch assembly fails here, inside Add's catch, not in the caller.
        private static IProbe CreateSearchProbe() => new SearchIndexProbe(new SitecoreSearchIndexStateSource());

        private static void Add(List<IProbe> probes, string name, Func<IProbe> create)
        {
            try
            {
                probes.Add(create());
            }
            catch (Exception ex)
            {
                CountersLog.Warn("probe '" + name + "' is not available on this server and was skipped.", ex);
            }
        }
    }
}
