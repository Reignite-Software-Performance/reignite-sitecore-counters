using System.Diagnostics.Metrics;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.RenderingHost.Telemetry;

/// <summary>
/// The TAGGED view of the same counters: a <see cref="Meter"/> named
/// <c>Reignite.Sitecore.RenderingHost</c> - collect it with
/// <c>.AddMeter("Reignite.Sitecore.RenderingHost")</c>. The name differs from the EventSource
/// (<c>Reignite.Sitecore</c>) so subscribing to one never also collects the other and doubles every value.
/// </summary>
/// <remarks>
/// Instrument names are exactly the counter names, so a dashboard reads the same name from either
/// transport. Durations are <see cref="Histogram{T}"/> in milliseconds (unit <c>ms</c>), so an
/// OpenTelemetry backend gets percentiles the EventCounter mean cannot give; counts are
/// <see cref="Counter{T}"/>. Tags carry what an EventCounter cannot: the layout handler, the Edge
/// host and status code, the error type.
/// </remarks>
public sealed class RenderingHostMeter : IDisposable
{
    /// <summary>The meter name; distinct from the EventSource name (see the type remarks).</summary>
    public const string MeterName = CounterNames.MeterName;

    /// <summary>Tag: the Layout Service handler name (the <c>HandlerRegistry</c> key).</summary>
    public const string HandlerTag = "handler";

    /// <summary>Tag: the exception type of a failed layout request.</summary>
    public const string ErrorTypeTag = "error.type";

    /// <summary>Tag: the Edge host (the OpenTelemetry semantic-convention name).</summary>
    public const string ServerAddressTag = "server.address";

    /// <summary>Tag: the Edge HTTP status code (the OpenTelemetry semantic-convention name).</summary>
    public const string StatusCodeTag = "http.response.status_code";

    /// <summary>Process-wide instance, like the EventSource.</summary>
    public static readonly RenderingHostMeter Instance = new();

    private readonly Meter _meter;
    private readonly Histogram<double> _layoutRequestMs;
    private readonly Counter<long> _layoutRequestCount;
    private readonly Counter<long> _layoutRequestErrorsCount;
    private readonly Histogram<double> _edgeRequestMs;
    private readonly Counter<long> _edgeRequestCount;
    private readonly Counter<long> _edgeThrottledCount;
    private readonly Histogram<double> _pageRenderMs;
    private readonly Counter<long> _pageLayoutErrorsCount;

    private RenderingHostMeter()
    {
        _meter = new Meter(MeterName);
        _layoutRequestMs = _meter.CreateHistogram<double>(CounterNames.Layout.RequestMs, "ms", "Layout Service request time, by handler.");
        _layoutRequestCount = _meter.CreateCounter<long>(CounterNames.Layout.RequestCount, description: "Layout Service requests, by handler.");
        _layoutRequestErrorsCount = _meter.CreateCounter<long>(CounterNames.Layout.RequestErrorsCount, description: "Layout Service requests that returned errors or threw, by handler and error type.");
        _edgeRequestMs = _meter.CreateHistogram<double>(CounterNames.Edge.RequestMs, "ms", "Experience Edge request time, by host and status code.");
        _edgeRequestCount = _meter.CreateCounter<long>(CounterNames.Edge.RequestCount, description: "Experience Edge requests, by host and status code.");
        _edgeThrottledCount = _meter.CreateCounter<long>(CounterNames.Edge.ThrottledCount, description: "Experience Edge requests answered HTTP 429, by host.");
        _pageRenderMs = _meter.CreateHistogram<double>(CounterNames.Page.RenderMs, "ms", "Page request time minus the Layout Service time spent on it.");
        _pageLayoutErrorsCount = _meter.CreateCounter<long>(CounterNames.Page.LayoutErrorsCount, description: "Pages served after a layout request returned errors or threw.");
    }

    /// <summary>The underlying meter, so a host or a test can subscribe to it directly.</summary>
    public Meter Meter => _meter;

    internal void RecordLayoutRequest(string handler, double elapsedMs, string? errorType)
    {
        var handlerTag = new KeyValuePair<string, object?>(HandlerTag, handler);
        _layoutRequestMs.Record(elapsedMs, handlerTag);
        _layoutRequestCount.Add(1, handlerTag);
        if (errorType is not null)
        {
            _layoutRequestErrorsCount.Add(1, handlerTag, new KeyValuePair<string, object?>(ErrorTypeTag, errorType));
        }
    }

    internal void RecordEdgeRequest(string host, int? statusCode, double elapsedMs, bool throttled)
    {
        var hostTag = new KeyValuePair<string, object?>(ServerAddressTag, host);
        var statusTag = new KeyValuePair<string, object?>(StatusCodeTag, statusCode);
        _edgeRequestMs.Record(elapsedMs, hostTag, statusTag);
        _edgeRequestCount.Add(1, hostTag, statusTag);
        if (throttled)
        {
            _edgeThrottledCount.Add(1, hostTag);
        }
    }

    internal void RecordPage(double renderMs, bool layoutErrors)
    {
        _pageRenderMs.Record(renderMs);
        if (layoutErrors)
        {
            _pageLayoutErrorsCount.Add(1);
        }
    }

    /// <inheritdoc />
    public void Dispose() => _meter.Dispose();
}
