namespace Reignite.Sitecore.Counters.Collection
{
    /// <summary>
    /// The timing accumulators the event-driven hooks write into, drained by <see cref="Probes.TimingsProbe"/>.
    /// Static because Sitecore creates hook objects from config (event handlers, the Solr factory,
    /// the xConnect handler, the HTTP module) and offers them no shared container across 9.0 - 10.4.
    /// </summary>
    internal static class Timings
    {
        public static readonly TimingAccumulator Publishing = new TimingAccumulator();
        public static readonly TimingAccumulator Indexing = new TimingAccumulator();
        public static readonly TimingAccumulator Rebuild = new TimingAccumulator();
        public static readonly TimingAccumulator SearchQuery = new TimingAccumulator();
        public static readonly TimingAccumulator XConnectRequest = new TimingAccumulator();
        public static readonly TimingAccumulator SessionAcquire = new TimingAccumulator();
        public static readonly TimingAccumulator SessionRelease = new TimingAccumulator();
    }
}
