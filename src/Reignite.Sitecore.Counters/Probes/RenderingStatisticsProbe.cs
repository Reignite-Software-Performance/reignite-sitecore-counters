using System;
using System.Collections.Generic;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.Probes
{
    /// <summary>
    /// Requests, renderings, rendering cache hit rate and the slowest rendering this tick, from
    /// <c>Sitecore.Diagnostics.Statistics</c> - the data behind <c>/sitecore/admin/stats.aspx</c>.
    /// </summary>
    /// <remarks>
    /// This source, not the <c>PresentationCount</c> counters: those are only incremented by WebForms
    /// (<c>WebControl</c>, <c>PageContext</c>), so on an MVC site they stay at 0. Statistics is fed by
    /// both - WebForms via <c>WebControl</c>, MVC via the <c>mvc.renderRendering</c> pipeline's
    /// <c>RecordStatistic</c> - and request timing by Sitecore's HTTP module for every request it
    /// handles (verified against Sitecore.Kernel / Sitecore.Mvc 10.4). Statistics are cleared every
    /// <c>Statistics.CleanupRenderingStatisticsInterval</c>; a counter going backwards is a clear, and
    /// its new value is then the delta.
    /// </remarks>
    internal sealed class RenderingStatisticsProbe : IProbe
    {
        private readonly IRenderingStatisticsSource _source;
        private readonly Dictionary<string, RenderingSample> _last = new Dictionary<string, RenderingSample>(StringComparer.Ordinal);
        private long? _lastCount;
        private double _lastTotalMs;

        public RenderingStatisticsProbe(IRenderingStatisticsSource source) => _source = source;

        public string Name => "rendering-statistics";

        public void Collect(IMetricSink sink)
        {
            CollectRequests(sink);
            CollectRenderings(sink);
        }

        private void CollectRequests(IMetricSink sink)
        {
            var count = _source.RequestCount;
            var totalMs = _source.RequestTimeMs;
            if (_lastCount is long last)
            {
                var requests = count >= last ? count - last : count;
                var time = totalMs >= _lastTotalMs ? totalMs - _lastTotalMs : totalMs;
                sink.Write(CounterNames.Rendering.RequestsCount, requests);
                if (requests > 0)
                {
                    sink.Write(CounterNames.Rendering.RequestMs, time / requests);
                }
            }

            _lastCount = count;
            _lastTotalMs = totalMs;
        }

        private void CollectRenderings(IMetricSink sink)
        {
            long renders = 0;
            long fromCache = 0;
            double? slowest = null;
            var seen = new Dictionary<string, RenderingSample>(StringComparer.Ordinal);
            var baseline = _last.Count == 0;

            foreach (var current in _source.GetRenderings())
            {
                seen[current.Key] = current;
                if (baseline)
                {
                    continue;
                }

                _last.TryGetValue(current.Key, out var previous);
                var cleared = current.RenderCount < previous.RenderCount;
                var deltaRenders = cleared ? current.RenderCount : current.RenderCount - previous.RenderCount;
                if (deltaRenders <= 0)
                {
                    continue;
                }

                var deltaCache = cleared ? current.UsedCache : current.UsedCache - previous.UsedCache;
                var deltaMs = cleared ? current.TotalMs : current.TotalMs - previous.TotalMs;
                renders += deltaRenders;
                fromCache += Math.Max(0, deltaCache);
                var average = Math.Max(0, deltaMs) / deltaRenders;
                slowest = slowest.HasValue ? Math.Max(slowest.Value, average) : average;
            }

            // Replace, not merge: renderings Statistics has forgotten (a clear) are forgotten here too,
            // so this dictionary never outgrows the site's own set of renderings.
            _last.Clear();
            foreach (var pair in seen)
            {
                _last[pair.Key] = pair.Value;
            }

            if (baseline && seen.Count > 0)
            {
                return;
            }

            sink.Write(CounterNames.Rendering.RenderingsCount, renders);
            if (renders > 0)
            {
                sink.Write(CounterNames.Rendering.CacheHitRate, Math.Min(100d, 100d * fromCache / renders));
                sink.Write(CounterNames.Rendering.SlowestMs, slowest ?? 0);
            }
        }
    }

    internal readonly struct RenderingSample
    {
        public RenderingSample(string key, long renderCount, long usedCache, double totalMs)
        {
            Key = key;
            RenderCount = renderCount;
            UsedCache = usedCache;
            TotalMs = totalMs;
        }

        /// <summary>Site + rendering trace name: Statistics keeps one entry per pair.</summary>
        public string Key { get; }

        public long RenderCount { get; }

        public long UsedCache { get; }

        public double TotalMs { get; }
    }

    internal interface IRenderingStatisticsSource
    {
        long RequestCount { get; }

        double RequestTimeMs { get; }

        IEnumerable<RenderingSample> GetRenderings();
    }

    internal sealed class SitecoreRenderingStatisticsSource : IRenderingStatisticsSource
    {
        public long RequestCount => global::Sitecore.Diagnostics.Statistics.RequestCount;

        public double RequestTimeMs => global::Sitecore.Diagnostics.Statistics.RequestTime.TotalMilliseconds;

        public IEnumerable<RenderingSample> GetRenderings()
        {
            // Materialized: 9.x hands out the live dictionary's Values, which a concurrent first render
            // can invalidate mid-enumeration (the collector logs that and retries next tick); 10.4
            // returns a copy. RenderCount, UsedCache, TotalTime, SiteName and TraceName are identical
            // 9.0 - 10.4.
            var samples = new List<RenderingSample>();
            foreach (var rendering in global::Sitecore.Diagnostics.Statistics.RenderingStatistics)
            {
                samples.Add(new RenderingSample(
                    rendering.SiteName + "|" + rendering.TraceName,
                    rendering.RenderCount,
                    rendering.UsedCache,
                    rendering.TotalTime.TotalMilliseconds));
            }

            return samples;
        }
    }
}
