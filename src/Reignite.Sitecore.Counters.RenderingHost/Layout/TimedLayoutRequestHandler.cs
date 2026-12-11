using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Reignite.Sitecore.Counters.RenderingHost.Page;
using Reignite.Sitecore.Counters.RenderingHost.Telemetry;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Interfaces;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Request;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Response;

namespace Reignite.Sitecore.Counters.RenderingHost.Layout;

/// <summary>
/// Times every Layout Service request made through one registered handler (REST or GraphQL):
/// <c>layout-request-ms</c>, <c>layout-request-count</c>, and <c>layout-request-errors-count</c>
/// when the response carries errors (<see cref="SitecoreLayoutResponse.HasErrors"/> - which is how
/// the SDK reports HTTP failures, rather than throwing) or the call throws. Exceptions propagate
/// unchanged. The elapsed time is also added to the current page's <see cref="PageLayoutTiming"/>
/// so the page middleware can subtract it from the page time.
/// </summary>
public sealed class TimedLayoutRequestHandler : ILayoutRequestHandler
{
    private static int _noHttpContextLogged;

    private readonly IHttpContextAccessor? _httpContextAccessor;
    private readonly ILogger _logger;

    /// <summary>Wraps <paramref name="inner"/>, registered as <paramref name="handlerName"/>.</summary>
    public TimedLayoutRequestHandler(
        ILayoutRequestHandler inner,
        string handlerName,
        IHttpContextAccessor? httpContextAccessor = null,
        ILogger<TimedLayoutRequestHandler>? logger = null)
    {
        Inner = inner ?? throw new ArgumentNullException(nameof(inner));
        HandlerName = handlerName ?? throw new ArgumentNullException(nameof(handlerName));
        _httpContextAccessor = httpContextAccessor;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
    }

    /// <summary>The handler being timed.</summary>
    public ILayoutRequestHandler Inner { get; }

    /// <summary>The handler's registry name, used as the <c>handler</c> tag.</summary>
    public string HandlerName { get; }

    /// <inheritdoc />
    public async Task<SitecoreLayoutResponse> Request(SitecoreLayoutRequest request, string handlerName)
    {
        var started = Stopwatch.GetTimestamp();
        SitecoreLayoutResponse response;
        try
        {
            response = await Inner.Request(request, handlerName).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Record(Stopwatch.GetElapsedTime(started), ex.GetType().Name);
            throw;
        }

        string? errorType = null;
        if (response is null)
        {
            errorType = "NullResponse";
        }
        else if (response.HasErrors)
        {
            errorType = response.Errors.FirstOrDefault()?.GetType().Name ?? "LayoutServiceError";
        }

        Record(Stopwatch.GetElapsedTime(started), errorType);
        return response!;
    }

    private void Record(TimeSpan elapsed, string? errorType)
    {
        RenderingHostTelemetry.RecordLayoutRequest(HandlerName, elapsed, errorType);

        var page = PageLayoutTiming.For(_httpContextAccessor?.HttpContext);
        if (page is not null)
        {
            page.AddLayoutCall(elapsed, errorType is not null);
            return;
        }

        // Not a skip of the layout counters (recorded above) - only of the page split. Logged once
        // per process: a background prefetch would otherwise log on every call.
        if (Interlocked.Exchange(ref _noHttpContextLogged, 1) == 0)
        {
            _logger.LogInformation(
                "Reignite.Sitecore: layout request via handler '{Handler}' ran outside a page request timed by the page middleware ({Reason}); it is counted in layout-request-* but cannot be subtracted from page-render-ms. Logged once.",
                HandlerName,
                _httpContextAccessor is null ? "no IHttpContextAccessor registered" : _httpContextAccessor.HttpContext is null ? "no current HttpContext" : "page middleware not in the pipeline");
        }
    }
}
