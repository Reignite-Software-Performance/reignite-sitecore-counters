using System.Collections.Generic;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.Probes
{
    /// <summary>
    /// Total cache memory, and how many caches are at or near their limit (a full cache scavenges or
    /// clears, which is what turns a healthy hit rate into a database storm).
    /// </summary>
    internal sealed class CacheSizeProbe : IProbe
    {
        /// <summary>A cache at 95 % of its MaxSize or more counts as full.</summary>
        internal const double FullThreshold = 0.95;

        private readonly ICacheSizeSource _source;

        public CacheSizeProbe(ICacheSizeSource source) => _source = source;

        public string Name => "cache-size";

        public void Collect(IMetricSink sink)
        {
            long total = 0;
            var full = 0;
            foreach (var cache in _source.GetCaches())
            {
                total += cache.Size;
                if (cache.MaxSize > 0 && cache.Size >= cache.MaxSize * FullThreshold)
                {
                    full++;
                }
            }

            sink.Write(CounterNames.Cache.SizeBytes, total);
            sink.Write(CounterNames.Cache.FullCount, full);
        }
    }

    internal readonly struct CacheSize
    {
        public CacheSize(string name, long size, long maxSize)
        {
            Name = name;
            Size = size;
            MaxSize = maxSize;
        }

        public string Name { get; }

        public long Size { get; }

        public long MaxSize { get; }
    }

    internal interface ICacheSizeSource
    {
        IEnumerable<CacheSize> GetCaches();
    }

    internal sealed class SitecoreCacheSizeSource : ICacheSizeSource
    {
        public IEnumerable<CacheSize> GetCaches()
        {
            // CacheManager.GetAllCaches() / ICacheInfo: identical 9.0 - 10.4. This is what
            // /sitecore/admin/cache.aspx reads.
            foreach (var cache in global::Sitecore.Caching.CacheManager.GetAllCaches())
            {
                yield return new CacheSize(cache.Name, cache.Size, cache.MaxSize);
            }
        }
    }
}
