namespace Reignite.Sitecore.Counters.Collection
{
    /// <summary>Where a probe writes a measurement. Production writes to the EventSource; tests capture.</summary>
    internal interface IMetricSink
    {
        void Write(string name, double value);
    }

    internal sealed class EventSourceMetricSink : IMetricSink
    {
        public static readonly EventSourceMetricSink Instance = new EventSourceMetricSink();

        public void Write(string name, double value) => Telemetry.SitecoreEventSource.Log.Metric(name, value);
    }
}
