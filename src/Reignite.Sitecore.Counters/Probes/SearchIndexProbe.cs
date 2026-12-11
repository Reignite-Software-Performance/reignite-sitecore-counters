using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.Probes
{
    /// <summary>How many search indexes are rebuilding right now (a rebuild on a CD is an outage in waiting).</summary>
    internal sealed class SearchIndexProbe : IProbe
    {
        private readonly ISearchIndexStateSource _source;

        public SearchIndexProbe(ISearchIndexStateSource source) => _source = source;

        public string Name => "search-indexes";

        public void Collect(IMetricSink sink) => sink.Write(CounterNames.Search.IndexesRebuildingCount, _source.RebuildingCount());
    }

    internal interface ISearchIndexStateSource
    {
        int RebuildingCount();
    }

    internal sealed class SitecoreSearchIndexStateSource : ISearchIndexStateSource
    {
        public int RebuildingCount()
        {
            var rebuilding = 0;
            foreach (var index in global::Sitecore.ContentSearch.ContentSearchManager.Indexes)
            {
                if (global::Sitecore.ContentSearch.Maintenance.IndexCustodian.IsRebuilding(index))
                {
                    rebuilding++;
                }
            }

            return rebuilding;
        }
    }
}
