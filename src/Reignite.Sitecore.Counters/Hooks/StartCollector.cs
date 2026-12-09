using System;
using System.Collections.Generic;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Configuration;
using Reignite.Sitecore.Counters.Probes;

namespace Reignite.Sitecore.Counters.Hooks
{
    /// <summary>
    /// <c>initialize</c> pipeline processor (added by the package's config patch). Builds the probes and
    /// starts the collector. The <c>initialize</c> processor signature, <c>Process(PipelineArgs)</c>, is
    /// the same on every Sitecore version, which is why this - and not <c>IServicesConfigurator</c>,
    /// whose Microsoft.Extensions.DependencyInjection version changes from 1.0 to 7.0 across 9.0 - 10.4
    /// - is the entry point.
    /// </summary>
    public sealed class StartCollector
    {
        private static readonly object Gate = new object();
        private static MetricCollector? _collector;

        public void Process(global::Sitecore.Pipelines.PipelineArgs args)
        {
            try
            {
                Start(CountersSettings.FromSitecore(), BuildSitecoreProbes);
            }
            catch (Exception ex)
            {
                // Never take the site down: a counters package that breaks startup is worse than none.
                CountersLog.Warn("could not start; no counters will be published.", ex);
            }
        }

        internal static MetricCollector? Start(CountersSettings settings, Func<CountersSettings, IReadOnlyList<IProbe>> probes)
        {
            if (!settings.Enabled)
            {
                CountersLog.Info("disabled by setting " + CountersSettings.EnabledSetting + "; nothing will be published.");
                return null;
            }

            lock (Gate)
            {
                if (_collector != null)
                {
                    return _collector;
                }

                _collector = new MetricCollector(probes(settings), EventSourceMetricSink.Instance);
                _collector.Start(settings.Interval);
                return _collector;
            }
        }

        internal static void StopForTests()
        {
            lock (Gate)
            {
                _collector?.Dispose();
                _collector = null;
            }
        }

        /// <summary>
        /// Each probe is constructed separately so one whose Sitecore type is missing (for example
        /// ContentSearch on a server without it) is skipped and logged without losing the others.
        /// </summary>
        private static IReadOnlyList<IProbe> BuildSitecoreProbes(CountersSettings settings)
        {
            var probes = new List<IProbe>();
            Add(probes, "sitecore-counters", () => new SitecoreCountersProbe(new SitecoreCumulativeCounterReader()));
            Add(probes, "cache-size", () => new CacheSizeProbe(new SitecoreCacheSizeSource()));
            Add(probes, "rendering-statistics", () => new RenderingStatisticsProbe(new SitecoreRenderingStatisticsSource()));
            Add(probes, "jobs", () => new JobsProbe(new SitecoreJobStateSource()));
            if (settings.EventQueueDatabases.Count > 0)
            {
                Add(probes, "eventqueue", () => new EventQueueProbe(new SitecoreEventQueueBacklogSource(settings.EventQueueDatabases)));
            }
            else
            {
                CountersLog.Info("event queue backlog is not measured: " + CountersSettings.EventQueueDatabasesSetting + " is empty.");
            }

            Add(probes, "search-indexes", CreateSearchProbe);
            Add(probes, "timings", () => new TimingsProbe(HookState.Current));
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
