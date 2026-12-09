using System;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.Probes
{
    /// <summary>
    /// Request time and the slowest rendering, from the data behind <c>/sitecore/admin/stats.aspx</c>
    /// (<c>Sitecore.Diagnostics.Statistics</c>, on by default via <c>Statistics.CollectRenderingData</c>).
    /// </summary>
    internal sealed class RenderingStatisticsProbe : IProbe
    {
        private readonly IRenderingStatisticsSource _source;
        private long? _lastCount;
        private double _lastTotalMs;

        public RenderingStatisticsProbe(IRenderingStatisticsSource source) => _source = source;

        public string Name => "rendering-statistics";

        public void Collect(IMetricSink sink)
        {
            var count = _source.RequestCount;
            var totalMs = _source.RequestTimeMs;

            if (_lastCount is long last && count > last && totalMs >= _lastTotalMs)
            {
                sink.Write(CounterNames.Rendering.RequestMs, (totalMs - _lastTotalMs) / (count - last));
            }

            _lastCount = count;
            _lastTotalMs = totalMs;

            var slowest = _source.SlowestAverageRenderingMs;
            if (slowest.HasValue)
            {
                sink.Write(CounterNames.Rendering.SlowestMs, slowest.Value);
            }
        }
    }

    internal interface IRenderingStatisticsSource
    {
        long RequestCount { get; }

        double RequestTimeMs { get; }

        /// <summary>The highest per-rendering average render time, or null when there are no renderings yet.</summary>
        double? SlowestAverageRenderingMs { get; }
    }

    internal sealed class SitecoreRenderingStatisticsSource : IRenderingStatisticsSource
    {
        public long RequestCount => global::Sitecore.Diagnostics.Statistics.RequestCount;

        public double RequestTimeMs => global::Sitecore.Diagnostics.Statistics.RequestTime.TotalMilliseconds;

        public double? SlowestAverageRenderingMs
        {
            get
            {
                double? max = null;
                // 9.x enumerates the live dictionary; a concurrent first render can throw here, which
                // the collector logs and retries on the next tick. 10.4 returns a copy.
                foreach (var rendering in global::Sitecore.Diagnostics.Statistics.RenderingStatistics)
                {
                    if (rendering.RenderCount <= 0)
                    {
                        continue;
                    }

                    var average = rendering.TotalTime.TotalMilliseconds / rendering.RenderCount;
                    max = max.HasValue ? Math.Max(max.Value, average) : average;
                }

                return max;
            }
        }
    }
}
