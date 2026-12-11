using System.Diagnostics.Metrics;
using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Reignite.Sitecore.Counters.RenderingHost.Telemetry;

namespace Reignite.Sitecore.Counters.RenderingHost.Edge;

/// <summary>
/// Experience Edge (GraphQL) timing from the runtime's own <c>System.Net.Http</c> meter.
/// </summary>
/// <remarks>
/// The SDK's GraphQL handler talks to Edge through <c>GraphQLHttpClient</c>, which creates its own
/// <c>HttpClient</c> and bypasses <c>IHttpClientFactory</c> - so no DelegatingHandler can see it.
/// The runtime meter sees every HttpClient in the process (factory-created or not), and
/// <c>http.client.request.duration</c> carries the host and status code; filtering on the
/// configured Edge hosts gives <c>edge-request-ms</c>, <c>edge-request-count</c> and, on HTTP 429,
/// <c>edge-throttled-count</c>. A request that failed with no response (DNS, connection reset)
/// has no status code; it is counted with a null status.
/// </remarks>
internal sealed class EdgeRequestListener : IHostedService, IDisposable
{
    internal const string HttpMeterName = "System.Net.Http";
    internal const string DurationInstrumentName = "http.client.request.duration";
    internal const string ServerAddressTag = "server.address";
    internal const string StatusCodeTag = "http.response.status_code";

    private readonly bool _enabled;
    private readonly string[] _hosts;
    private readonly ILogger<EdgeRequestListener> _logger;
    private MeterListener? _listener;
    private int _instrumentSeen;

    public EdgeRequestListener(IOptions<RenderingHostCountersOptions> options, ILogger<EdgeRequestListener> logger)
    {
        _enabled = options.Value.Enabled;
        _hosts = (options.Value.EdgeHosts ?? Array.Empty<string>())
            .Where(h => !string.IsNullOrWhiteSpace(h))
            .Select(h => h.Trim().TrimEnd('.'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        _logger = logger;
    }

    /// <summary>The normalised host list matched against <c>server.address</c>.</summary>
    internal IReadOnlyList<string> Hosts => _hosts;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_enabled)
        {
            _logger.LogInformation("Reignite.Sitecore: rendering-host counters are disabled (Enabled=false); Experience Edge requests are not measured.");
            return Task.CompletedTask;
        }

        if (_hosts.Length == 0)
        {
            _logger.LogWarning("Reignite.Sitecore: EdgeHosts is empty; Experience Edge requests are not measured and edge-* will stay at zero.");
            return Task.CompletedTask;
        }

        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == HttpMeterName && instrument.Name == DurationInstrumentName)
                {
                    l.EnableMeasurementEvents(instrument);
                    if (Interlocked.Exchange(ref _instrumentSeen, 1) == 0)
                    {
                        _logger.LogDebug("Reignite.Sitecore: subscribed to {Meter}/{Instrument}.", HttpMeterName, DurationInstrumentName);
                    }
                }
            },
        };
        listener.SetMeasurementEventCallback<double>((_, seconds, tags, _) => HandleMeasurement(seconds, tags));
        listener.Start();
        _listener = listener;

        _logger.LogInformation("Reignite.Sitecore: measuring Experience Edge requests to {Hosts} from the {Meter} meter.", string.Join(", ", _hosts), HttpMeterName);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _listener, null)?.Dispose();
    }

    /// <summary>
    /// Handles one <c>http.client.request.duration</c> measurement (seconds). Returns true when it
    /// was an Edge request and was recorded; false when its host is not an Edge host.
    /// </summary>
    internal bool HandleMeasurement(double seconds, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        string? host = null;
        int? status = null;
        foreach (var tag in tags)
        {
            if (tag.Key == ServerAddressTag)
            {
                host = tag.Value as string;
            }
            else if (tag.Key == StatusCodeTag)
            {
                status = ToStatusCode(tag.Value);
            }
        }

        if (host is null || !IsEdgeHost(host))
        {
            return false;
        }

        RenderingHostTelemetry.RecordEdgeRequest(host, status, seconds * 1000d);
        return true;
    }

    internal bool IsEdgeHost(string host)
    {
        host = host.TrimEnd('.');
        foreach (var edge in _hosts)
        {
            if (host.Equals(edge, StringComparison.OrdinalIgnoreCase)
                || (host.Length > edge.Length
                    && host.EndsWith(edge, StringComparison.OrdinalIgnoreCase)
                    && host[host.Length - edge.Length - 1] == '.'))
            {
                return true;
            }
        }

        return false;
    }

    private static int? ToStatusCode(object? value) => value switch
    {
        int i => i,
        long l => (int)l,
        short s => s,
        string text when int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => null,
    };
}
