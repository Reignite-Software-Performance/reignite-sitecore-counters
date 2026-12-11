namespace Reignite.Sitecore.Counters.Collection
{
    /// <summary>One source of measurements, read once per collection tick.</summary>
    internal interface IProbe
    {
        /// <summary>Short name used in log lines.</summary>
        string Name { get; }

        /// <summary>Reads the source and writes this tick's values. May throw; the collector isolates it.</summary>
        void Collect(IMetricSink sink);
    }
}
