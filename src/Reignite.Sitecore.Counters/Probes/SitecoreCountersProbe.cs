using System.Collections.Generic;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.Probes
{
    /// <summary>
    /// Sitecore's own built-in counters (<c>Sitecore.Diagnostics.PerformanceCounters.*Count</c>):
    /// caches, data, renderings, pipelines, jobs, events and logging.
    /// </summary>
    /// <remarks>
    /// The richest source there is, and it works on Azure App Service: <c>AmountPerSecondCounter.Value</c>
    /// counts in memory even when <c>Counters.Enabled</c> is false or the Windows counter categories
    /// are not installed (verified against Sitecore.Kernel 9.0, 9.3 and 10.4). Sitecore's in-memory
    /// increment is not atomic, so under heavy concurrency the counts are slightly low.
    /// </remarks>
    internal sealed class SitecoreCountersProbe : IProbe
    {
        private readonly ICumulativeCounterReader _reader;
        private readonly Dictionary<string, CumulativeDelta> _deltas = new Dictionary<string, CumulativeDelta>();

        public SitecoreCountersProbe(ICumulativeCounterReader reader) => _reader = reader;

        public string Name => "sitecore-counters";

        public void Collect(IMetricSink sink)
        {
            var raw = _reader.Read();
            var d = new Dictionary<string, long>(raw.Count);
            foreach (var pair in raw)
            {
                if (!_deltas.TryGetValue(pair.Key, out var delta))
                {
                    delta = new CumulativeDelta();
                    _deltas[pair.Key] = delta;
                }

                d[pair.Key] = delta.Next(pair.Value);
            }

            long Get(string key) => d.TryGetValue(key, out var v) ? v : 0;

            var hits = Get(SitecoreCounterKeys.CacheHits);
            var misses = Get(SitecoreCounterKeys.CacheMisses);
            sink.Write(CounterNames.Cache.HitsCount, hits);
            sink.Write(CounterNames.Cache.MissesCount, misses);
            sink.Write(CounterNames.Cache.ClearingsCount, Get(SitecoreCounterKeys.CacheClearings));
            WriteRate(sink, CounterNames.Cache.HitRate, hits, hits + misses);
            WriteRate(sink, CounterNames.Cache.DataHitRate, Get(SitecoreCounterKeys.DataCacheHits), Get(SitecoreCounterKeys.DataCacheHits) + Get(SitecoreCounterKeys.DataCacheMisses));
            WriteRate(sink, CounterNames.Cache.HtmlHitRate, Get(SitecoreCounterKeys.HtmlCacheHits), Get(SitecoreCounterKeys.HtmlCacheHits) + Get(SitecoreCounterKeys.HtmlCacheMisses));
            WriteRate(sink, CounterNames.Cache.PathHitRate, Get(SitecoreCounterKeys.PathCacheHits), Get(SitecoreCounterKeys.PathCacheHits) + Get(SitecoreCounterKeys.PathCacheMisses));
            WriteRate(sink, CounterNames.Cache.RegistryHitRate, Get(SitecoreCounterKeys.RegistryCacheHits), Get(SitecoreCounterKeys.RegistryCacheHits) + Get(SitecoreCounterKeys.RegistryCacheMisses));

            sink.Write(CounterNames.Data.ItemsAccessedCount, Get(SitecoreCounterKeys.DataItemsAccessed));
            sink.Write(CounterNames.Data.PhysicalReadsCount, Get(SitecoreCounterKeys.DataPhysicalReads));
            sink.Write(CounterNames.Data.PhysicalWritesCount, Get(SitecoreCounterKeys.DataPhysicalWrites));
            sink.Write(CounterNames.Data.ClientReadsCount, Get(SitecoreCounterKeys.DataClientDataReads));

            sink.Write(CounterNames.Rendering.PagesGeneratedCount, Get(SitecoreCounterKeys.RenderingPagesGenerated));
            sink.Write(CounterNames.Rendering.RenderingsCount, Get(SitecoreCounterKeys.RenderingRenderingsRendered));
            // ControlsRenderedFromCache is a subset of ControlsRendered.
            WriteRate(sink, CounterNames.Rendering.CacheHitRate, Get(SitecoreCounterKeys.RenderingControlsRenderedFromCache), Get(SitecoreCounterKeys.RenderingControlsRendered));

            sink.Write(CounterNames.Pipeline.ExecutedCount, Get(SitecoreCounterKeys.PipelinesPipelinesExecuted));
            sink.Write(CounterNames.Pipeline.AbortedCount, Get(SitecoreCounterKeys.PipelinesPipelinesAborted));
            sink.Write(CounterNames.Pipeline.ProcessorsCount, Get(SitecoreCounterKeys.PipelinesProcessorsExecuted));
            sink.Write(CounterNames.Jobs.ExecutedCount, Get(SitecoreCounterKeys.JobsJobsExecuted));
            sink.Write(CounterNames.Publishing.ItemsQueuedCount, Get(SitecoreCounterKeys.PublishingItemsQueued));

            sink.Write(CounterNames.Events.RaisedCount, Get(SitecoreCounterKeys.EventsEventsRaised));
            sink.Write(CounterNames.Logging.ErrorsCount, Get(SitecoreCounterKeys.LoggingErrorsLogged) + Get(SitecoreCounterKeys.LoggingFatalsLogged));
            sink.Write(CounterNames.Logging.WarningsCount, Get(SitecoreCounterKeys.LoggingWarningsLogged));
        }

        /// <summary>A rate of nothing is not 0 %: with no lookups this tick the rate is not written.</summary>
        private static void WriteRate(IMetricSink sink, string name, long part, long whole)
        {
            if (whole <= 0)
            {
                return;
            }

            var rate = 100d * part / whole;
            sink.Write(name, rate > 100d ? 100d : rate);
        }
    }

    /// <summary>Reads the lifetime values of Sitecore's built-in counters, keyed by <see cref="SitecoreCounterKeys"/>.</summary>
    internal interface ICumulativeCounterReader
    {
        IReadOnlyDictionary<string, long> Read();
    }

    /// <summary>The Sitecore counter property names this package reads (identical in 9.0 - 10.4).</summary>
    internal static class SitecoreCounterKeys
    {
        public const string CacheHits = nameof(CacheHits);
        public const string CacheMisses = nameof(CacheMisses);
        public const string CacheClearings = nameof(CacheClearings);
        public const string DataCacheHits = nameof(DataCacheHits);
        public const string DataCacheMisses = nameof(DataCacheMisses);
        public const string HtmlCacheHits = nameof(HtmlCacheHits);
        public const string HtmlCacheMisses = nameof(HtmlCacheMisses);
        public const string PathCacheHits = nameof(PathCacheHits);
        public const string PathCacheMisses = nameof(PathCacheMisses);
        public const string RegistryCacheHits = nameof(RegistryCacheHits);
        public const string RegistryCacheMisses = nameof(RegistryCacheMisses);
        public const string DataItemsAccessed = nameof(DataItemsAccessed);
        public const string DataPhysicalReads = nameof(DataPhysicalReads);
        public const string DataPhysicalWrites = nameof(DataPhysicalWrites);
        public const string DataClientDataReads = nameof(DataClientDataReads);
        public const string RenderingPagesGenerated = nameof(RenderingPagesGenerated);
        public const string RenderingRenderingsRendered = nameof(RenderingRenderingsRendered);
        public const string RenderingControlsRendered = nameof(RenderingControlsRendered);
        public const string RenderingControlsRenderedFromCache = nameof(RenderingControlsRenderedFromCache);
        public const string PipelinesPipelinesExecuted = nameof(PipelinesPipelinesExecuted);
        public const string PipelinesPipelinesAborted = nameof(PipelinesPipelinesAborted);
        public const string PipelinesProcessorsExecuted = nameof(PipelinesProcessorsExecuted);
        public const string JobsJobsExecuted = nameof(JobsJobsExecuted);
        public const string PublishingItemsQueued = nameof(PublishingItemsQueued);
        public const string EventsEventsRaised = nameof(EventsEventsRaised);
        public const string LoggingErrorsLogged = nameof(LoggingErrorsLogged);
        public const string LoggingFatalsLogged = nameof(LoggingFatalsLogged);
        public const string LoggingWarningsLogged = nameof(LoggingWarningsLogged);
    }

    internal sealed class SitecoreCumulativeCounterReader : ICumulativeCounterReader
    {
        public IReadOnlyDictionary<string, long> Read()
        {
            // Plain static property reads against the 9.0 floor; the members are identical up to 10.4.
            return new Dictionary<string, long>
            {
                [SitecoreCounterKeys.CacheHits] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.CacheHits.Value,
                [SitecoreCounterKeys.CacheMisses] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.CacheMisses.Value,
                [SitecoreCounterKeys.CacheClearings] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.CacheClearings.Value,
                [SitecoreCounterKeys.DataCacheHits] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.DataCacheHits.Value,
                [SitecoreCounterKeys.DataCacheMisses] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.DataCacheMisses.Value,
                [SitecoreCounterKeys.HtmlCacheHits] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.HtmlCacheHits.Value,
                [SitecoreCounterKeys.HtmlCacheMisses] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.HtmlCacheMisses.Value,
                [SitecoreCounterKeys.PathCacheHits] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.PathCacheHits.Value,
                [SitecoreCounterKeys.PathCacheMisses] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.PathCacheMisses.Value,
                [SitecoreCounterKeys.RegistryCacheHits] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.RegistryCacheHits.Value,
                [SitecoreCounterKeys.RegistryCacheMisses] = global::Sitecore.Diagnostics.PerformanceCounters.CachingCount.RegistryCacheMisses.Value,
                [SitecoreCounterKeys.DataItemsAccessed] = global::Sitecore.Diagnostics.PerformanceCounters.DataCount.DataItemsAccessed.Value,
                [SitecoreCounterKeys.DataPhysicalReads] = global::Sitecore.Diagnostics.PerformanceCounters.DataCount.DataPhysicalReads.Value,
                [SitecoreCounterKeys.DataPhysicalWrites] = global::Sitecore.Diagnostics.PerformanceCounters.DataCount.DataPhysicalWrites.Value,
                [SitecoreCounterKeys.DataClientDataReads] = global::Sitecore.Diagnostics.PerformanceCounters.DataCount.DataClientDataReads.Value,
                [SitecoreCounterKeys.RenderingPagesGenerated] = global::Sitecore.Diagnostics.PerformanceCounters.PresentationCount.RenderingPagesGenerated.Value,
                [SitecoreCounterKeys.RenderingRenderingsRendered] = global::Sitecore.Diagnostics.PerformanceCounters.PresentationCount.RenderingRenderingsRendered.Value,
                [SitecoreCounterKeys.RenderingControlsRendered] = global::Sitecore.Diagnostics.PerformanceCounters.PresentationCount.RenderingControlsRendered.Value,
                [SitecoreCounterKeys.RenderingControlsRenderedFromCache] = global::Sitecore.Diagnostics.PerformanceCounters.PresentationCount.RenderingControlsRenderedFromCache.Value,
                [SitecoreCounterKeys.PipelinesPipelinesExecuted] = global::Sitecore.Diagnostics.PerformanceCounters.JobsCount.PipelinesPipelinesExecuted.Value,
                [SitecoreCounterKeys.PipelinesPipelinesAborted] = global::Sitecore.Diagnostics.PerformanceCounters.JobsCount.PipelinesPipelinesAborted.Value,
                [SitecoreCounterKeys.PipelinesProcessorsExecuted] = global::Sitecore.Diagnostics.PerformanceCounters.JobsCount.PipelinesProcessorsExecuted.Value,
                [SitecoreCounterKeys.JobsJobsExecuted] = global::Sitecore.Diagnostics.PerformanceCounters.JobsCount.JobsJobsExecuted.Value,
                [SitecoreCounterKeys.PublishingItemsQueued] = global::Sitecore.Diagnostics.PerformanceCounters.JobsCount.PublishingItemsQueued.Value,
                [SitecoreCounterKeys.EventsEventsRaised] = global::Sitecore.Diagnostics.PerformanceCounters.SystemCount.EventsEventsRaised.Value,
                [SitecoreCounterKeys.LoggingErrorsLogged] = global::Sitecore.Diagnostics.PerformanceCounters.SystemCount.LoggingErrorsLogged.Value,
                [SitecoreCounterKeys.LoggingFatalsLogged] = global::Sitecore.Diagnostics.PerformanceCounters.SystemCount.LoggingFatalsLogged.Value,
                [SitecoreCounterKeys.LoggingWarningsLogged] = global::Sitecore.Diagnostics.PerformanceCounters.SystemCount.LoggingWarningsLogged.Value,
            };
        }
    }
}
