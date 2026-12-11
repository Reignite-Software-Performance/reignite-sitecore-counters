namespace Reignite.Sitecore.Counters.RenderingHost.Telemetry;

/// <summary>Writes each measurement to both transports, so neither can drift from the other.</summary>
internal static class RenderingHostTelemetry
{
    internal static void RecordLayoutRequest(string handler, TimeSpan elapsed, string? errorType)
    {
        RenderingHostEventSource.Log.RecordLayoutRequest(elapsed.TotalMilliseconds, errorType is not null);
        RenderingHostMeter.Instance.RecordLayoutRequest(handler, elapsed.TotalMilliseconds, errorType);
    }

    internal static void RecordEdgeRequest(string host, int? statusCode, double elapsedMs)
    {
        var throttled = statusCode == 429;
        RenderingHostEventSource.Log.RecordEdgeRequest(elapsedMs, throttled);
        RenderingHostMeter.Instance.RecordEdgeRequest(host, statusCode, elapsedMs, throttled);
    }

    internal static void RecordPage(TimeSpan render, bool layoutErrors)
    {
        RenderingHostEventSource.Log.RecordPage(render.TotalMilliseconds, layoutErrors);
        RenderingHostMeter.Instance.RecordPage(render.TotalMilliseconds, layoutErrors);
    }
}
