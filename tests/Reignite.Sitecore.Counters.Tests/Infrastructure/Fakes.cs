using System;
using System.Collections.Generic;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Probes;

namespace Reignite.Sitecore.Counters.Tests.Infrastructure
{
    internal sealed class CapturingSink : IMetricSink
    {
        public List<KeyValuePair<string, double>> Writes { get; } = new List<KeyValuePair<string, double>>();

        public void Write(string name, double value) => Writes.Add(new KeyValuePair<string, double>(name, value));

        public double? Last(string name)
        {
            for (var i = Writes.Count - 1; i >= 0; i--)
            {
                if (Writes[i].Key == name)
                {
                    return Writes[i].Value;
                }
            }

            return null;
        }

        public bool Has(string name) => Last(name).HasValue;

        public void Clear() => Writes.Clear();
    }

    internal sealed class CapturingLog : ILogWriter
    {
        public List<string> Infos { get; } = new List<string>();

        public List<string> Warnings { get; } = new List<string>();

        public void Info(string message) => Infos.Add(message);

        public void Warn(string message, Exception? exception) => Warnings.Add(message + (exception is null ? "" : " | " + exception.Message));
    }

    internal sealed class FakeCounterReader : ICumulativeCounterReader
    {
        public Dictionary<string, long> Values { get; } = new Dictionary<string, long>();

        public IReadOnlyDictionary<string, long> Read() => new Dictionary<string, long>(Values);

        public void Add(string key, long amount) => Values[key] = (Values.TryGetValue(key, out var v) ? v : 0) + amount;
    }

    internal sealed class FakeCacheSizeSource : ICacheSizeSource
    {
        public List<CacheSize> Caches { get; } = new List<CacheSize>();

        public IEnumerable<CacheSize> GetCaches() => Caches;
    }

    internal sealed class FakeRenderingStatisticsSource : IRenderingStatisticsSource
    {
        public long RequestCount { get; set; }

        public double RequestTimeMs { get; set; }

        public Dictionary<string, RenderingSample> Renderings { get; } = new Dictionary<string, RenderingSample>();

        public void Render(string key, long renders, long fromCache, double totalMs)
        {
            Renderings.TryGetValue(key, out var s);
            Renderings[key] = new RenderingSample(key, s.RenderCount + renders, s.UsedCache + fromCache, s.TotalMs + totalMs);
        }

        public IEnumerable<RenderingSample> GetRenderings() => Renderings.Values;
    }

    internal sealed class FakeJobStateSource : IJobStateSource
    {
        public List<string> States { get; } = new List<string>();

        public IEnumerable<string> GetJobStates() => States;
    }

    internal sealed class FakeEventQueueSource : IEventQueueBacklogSource
    {
        public DateTime UtcNow { get; set; } = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

        public List<EventQueueBacklog> Backlogs { get; } = new List<EventQueueBacklog>();

        public IEnumerable<EventQueueBacklog> GetBacklogs() => Backlogs;
    }

    internal sealed class FakeSearchIndexSource : ISearchIndexStateSource
    {
        public int Rebuilding { get; set; }

        public int RebuildingCount() => Rebuilding;
    }

    internal sealed class DelegateProbe : IProbe
    {
        private readonly Action<IMetricSink> _collect;

        public DelegateProbe(string name, Action<IMetricSink> collect)
        {
            Name = name;
            _collect = collect;
        }

        public string Name { get; }

        public void Collect(IMetricSink sink) => _collect(sink);
    }
}
