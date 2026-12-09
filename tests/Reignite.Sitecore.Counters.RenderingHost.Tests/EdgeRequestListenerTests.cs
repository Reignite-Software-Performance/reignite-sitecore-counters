using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Reignite.Sitecore.Counters.RenderingHost.Edge;
using Reignite.Sitecore.Counters.RenderingHost.Telemetry;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.RenderingHost.Tests;

[Collection(TelemetryCollection.Name)]
public sealed class EdgeRequestListenerTests
{
    private static EdgeRequestListener Create(Action<RenderingHostCountersOptions>? configure = null)
    {
        var options = new RenderingHostCountersOptions();
        configure?.Invoke(options);
        return new EdgeRequestListener(Options.Create(options), NullLogger<EdgeRequestListener>.Instance);
    }

    private static KeyValuePair<string, object?>[] Tags(string host, object? status) => new[]
    {
        new KeyValuePair<string, object?>("http.request.method", "POST"),
        new KeyValuePair<string, object?>(EdgeRequestListener.ServerAddressTag, host),
        new KeyValuePair<string, object?>("server.port", 443),
        new KeyValuePair<string, object?>(EdgeRequestListener.StatusCodeTag, status),
    };

    [Fact]
    public void Defaults_are_the_two_Edge_hosts()
    {
        Assert.Equal(new[] { "edge-platform.sitecorecloud.io", "edge.sitecorecloud.io" }, Create().Hosts);
    }

    [Fact]
    public void An_Edge_request_is_recorded_in_milliseconds_with_host_and_status()
    {
        using var recorder = new MeasurementRecorder();

        Assert.True(Create().HandleMeasurement(0.125, Tags("edge-platform.sitecorecloud.io", 200)));

        var ms = Assert.Single(recorder.For(CounterNames.Edge.RequestMs));
        Assert.Equal(125d, ms.Value, 6);
        Assert.Equal("edge-platform.sitecorecloud.io", ms.Tags[RenderingHostMeter.ServerAddressTag]);
        Assert.Equal(200, ms.Tags[RenderingHostMeter.StatusCodeTag]);
        Assert.Single(recorder.For(CounterNames.Edge.RequestCount));
        Assert.Empty(recorder.For(CounterNames.Edge.ThrottledCount));
    }

    [Fact]
    public void A_429_is_counted_as_throttled()
    {
        using var recorder = new MeasurementRecorder();

        Assert.True(Create().HandleMeasurement(0.01, Tags("edge.sitecorecloud.io", 429)));

        Assert.Single(recorder.For(CounterNames.Edge.RequestCount));
        Assert.Single(recorder.For(CounterNames.Edge.ThrottledCount));
    }

    [Fact]
    public void Other_hosts_are_ignored()
    {
        using var recorder = new MeasurementRecorder();
        var listener = Create();

        Assert.False(listener.HandleMeasurement(0.01, Tags("cm.example.com", 200)));
        Assert.False(listener.HandleMeasurement(0.01, Tags("notedge.sitecorecloud.io.evil.com", 200)));
        Assert.False(listener.HandleMeasurement(0.01, Tags("xedge.sitecorecloud.io", 200)));
        Assert.False(listener.HandleMeasurement(0.01, new[] { new KeyValuePair<string, object?>(EdgeRequestListener.StatusCodeTag, 200) }));

        Assert.Empty(recorder.For(CounterNames.Edge.RequestCount));
    }

    [Fact]
    public void Subdomains_and_case_variants_match_and_hosts_are_configurable()
    {
        var listener = Create(o => o.EdgeHosts = new List<string> { "graphql.example.com" });

        Assert.True(listener.IsEdgeHost("GraphQL.Example.com"));
        Assert.True(listener.IsEdgeHost("eu.graphql.example.com"));
        Assert.True(listener.IsEdgeHost("graphql.example.com."));
        Assert.False(listener.IsEdgeHost("edge.sitecorecloud.io"));
    }

    [Fact]
    public void A_failed_request_without_a_status_code_still_counts()
    {
        using var recorder = new MeasurementRecorder();

        Assert.True(Create().HandleMeasurement(0.5, Tags("edge.sitecorecloud.io", null)));

        var count = Assert.Single(recorder.For(CounterNames.Edge.RequestCount));
        Assert.Null(count.Tags[RenderingHostMeter.StatusCodeTag]);
        Assert.Empty(recorder.For(CounterNames.Edge.ThrottledCount));
    }

    [Fact]
    public async Task The_listener_starts_and_stops_cleanly()
    {
        var listener = Create();
        await listener.StartAsync(CancellationToken.None);
        await listener.StopAsync(CancellationToken.None);
        listener.Dispose();
    }

    [Fact]
    public async Task A_real_HttpClient_request_to_an_Edge_host_is_measured_through_the_runtime_meter()
    {
        // A real socket round trip: the runtime records http.client.request.duration inside
        // SocketsHttpHandler, so a stub HttpMessageHandler would bypass the very meter under test.
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var edge = builder.Build();
        edge.MapPost("/api/graphql/v1", () => Results.StatusCode(429));
        await edge.StartAsync();
        var address = new Uri(edge.Urls.First());

        using var recorder = new MeasurementRecorder();
        var listener = Create(o => o.EdgeHosts = new List<string> { address.Host });
        await listener.StartAsync(CancellationToken.None);
        try
        {
            using var client = new HttpClient();
            using var response = await client.PostAsync(new Uri(address, "/api/graphql/v1"), new StringContent("{}"));
            Assert.Equal(429, (int)response.StatusCode);
        }
        finally
        {
            await listener.StopAsync(CancellationToken.None);
            await edge.StopAsync();
        }

        var count = Assert.Single(recorder.For(CounterNames.Edge.RequestCount, RenderingHostMeter.ServerAddressTag, address.Host));
        Assert.Equal(429, count.Tags[RenderingHostMeter.StatusCodeTag]);
        Assert.Single(recorder.For(CounterNames.Edge.ThrottledCount, RenderingHostMeter.ServerAddressTag, address.Host));
    }
}
