using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Reignite.Sitecore.Counters.RenderingHost.Telemetry;

namespace Reignite.Sitecore.Counters.RenderingHost.Page;

/// <summary>
/// Times the whole request and records <c>page-render-ms</c> = total minus the Layout Service time
/// the request spent (accumulated by <see cref="Layout.TimedLayoutRequestHandler"/>), and
/// <c>page-layout-errors-count</c> when a layout call failed. Only requests that made at least one
/// layout call are pages; static files, health checks and the like are not recorded.
/// </summary>
/// <remarks>
/// Layout calls made in parallel overlap in wall-clock time, so their sum can exceed the time they
/// actually cost the page; the render time is clamped at zero rather than going negative.
/// </remarks>
internal sealed class PageTimingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<PageTimingMiddleware> _logger;

    public PageTimingMiddleware(RequestDelegate next, ILogger<PageTimingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var timing = new PageLayoutTiming();
        context.Items[PageLayoutTiming.ItemsKey] = timing;
        var started = Stopwatch.GetTimestamp();
        try
        {
            await _next(context).ConfigureAwait(false);
        }
        finally
        {
            Complete(timing, Stopwatch.GetElapsedTime(started), context.Request.Path);
        }
    }

    private void Complete(PageLayoutTiming timing, TimeSpan total, PathString path)
    {
        if (timing.LayoutCalls == 0)
        {
            // Per request, so Trace: most requests to a rendering host (assets, health) are not pages.
            _logger.LogTrace("Reignite.Sitecore: request {Path} made no Layout Service call; not recorded as a page.", path);
            return;
        }

        var render = total - timing.LayoutElapsed;
        if (render < TimeSpan.Zero)
        {
            render = TimeSpan.Zero;
        }

        RenderingHostTelemetry.RecordPage(render, timing.HasLayoutErrors);
    }
}
