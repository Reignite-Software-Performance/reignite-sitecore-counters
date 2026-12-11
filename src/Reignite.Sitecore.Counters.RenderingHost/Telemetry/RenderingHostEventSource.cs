using System.Diagnostics.Tracing;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.RenderingHost.Telemetry;

/// <summary>
/// The EventCounters this package publishes, under the source <c>Reignite.Sitecore</c>: readable
/// with <c>dotnet-counters</c>, and collected by Application Insights / Datadog when configured.
/// </summary>
/// <remarks>
/// Every counter is created in the constructor, before anything can subscribe. An EventCounter
/// reports through a CounterGroup created by the first counter on the source, and the group arms
/// its polling timer when it handles the Enable command - it cannot handle a command that arrived
/// before it existed. A collector that attaches first (Application Insights subscribes at startup,
/// long before the first layout call) would otherwise arm nothing, and counters created later
/// would never be polled for it. Creating them up front also lists all of them, at zero, from the
/// first tick. (Verified on the Optimizely packages, which used to create them lazily.)
/// </remarks>
[EventSource(Name = CounterNames.EventSourceName)]
public sealed class RenderingHostEventSource : EventSource
{
    /// <summary>Process-wide instance: an EventSource name may only be registered once per process.</summary>
    public static readonly RenderingHostEventSource Log = new();

    private readonly EventCounter _layoutRequestMs;
    private readonly IncrementingEventCounter _layoutRequestCount;
    private readonly IncrementingEventCounter _layoutRequestErrorsCount;
    private readonly EventCounter _edgeRequestMs;
    private readonly IncrementingEventCounter _edgeRequestCount;
    private readonly IncrementingEventCounter _edgeThrottledCount;
    private readonly EventCounter _pageRenderMs;
    private readonly IncrementingEventCounter _pageLayoutErrorsCount;

    private RenderingHostEventSource()
    {
        _layoutRequestMs = Mean(CounterNames.Layout.RequestMs, "Layout Service request time");
        _layoutRequestCount = Count(CounterNames.Layout.RequestCount, "Layout Service requests");
        _layoutRequestErrorsCount = Count(CounterNames.Layout.RequestErrorsCount, "Layout Service request errors");
        _edgeRequestMs = Mean(CounterNames.Edge.RequestMs, "Experience Edge request time");
        _edgeRequestCount = Count(CounterNames.Edge.RequestCount, "Experience Edge requests");
        _edgeThrottledCount = Count(CounterNames.Edge.ThrottledCount, "Experience Edge requests throttled (HTTP 429)");
        _pageRenderMs = Mean(CounterNames.Page.RenderMs, "Page render time, excluding layout fetch");
        _pageLayoutErrorsCount = Count(CounterNames.Page.LayoutErrorsCount, "Pages served with layout errors");
    }

    private EventCounter Mean(string name, string displayName) =>
        new(name, this) { DisplayName = displayName, DisplayUnits = "ms" };

    private IncrementingEventCounter Count(string name, string displayName) =>
        new(name, this) { DisplayName = displayName, DisplayRateTimeScale = TimeSpan.FromSeconds(1) };

    internal void RecordLayoutRequest(double elapsedMs, bool failed)
    {
        _layoutRequestMs.WriteMetric(elapsedMs);
        _layoutRequestCount.Increment();
        if (failed)
        {
            _layoutRequestErrorsCount.Increment();
        }
    }

    internal void RecordEdgeRequest(double elapsedMs, bool throttled)
    {
        _edgeRequestMs.WriteMetric(elapsedMs);
        _edgeRequestCount.Increment();
        if (throttled)
        {
            _edgeThrottledCount.Increment();
        }
    }

    internal void RecordPage(double renderMs, bool layoutErrors)
    {
        _pageRenderMs.WriteMetric(renderMs);
        if (layoutErrors)
        {
            _pageLayoutErrorsCount.Increment();
        }
    }
}
