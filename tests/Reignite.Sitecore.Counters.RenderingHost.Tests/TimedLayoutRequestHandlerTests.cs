using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Reignite.Sitecore.Counters.RenderingHost.Layout;
using Reignite.Sitecore.Counters.RenderingHost.Telemetry;
using Reignite.Sitecore.Counters.Telemetry;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Configuration;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Exceptions;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Extensions;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Interfaces;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Request;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Response;

namespace Reignite.Sitecore.Counters.RenderingHost.Tests;

[Collection(TelemetryCollection.Name)]
public sealed class TimedLayoutRequestHandlerTests
{
    [Fact]
    public async Task Records_duration_and_count_for_a_successful_request()
    {
        using var recorder = new MeasurementRecorder();
        var handler = new TimedLayoutRequestHandler(new FakeHandler(TimeSpan.FromMilliseconds(60)), "timing-ok");

        var response = await handler.Request(new SitecoreLayoutRequest(), "timing-ok");

        Assert.False(response.HasErrors);
        var duration = Assert.Single(recorder.For(CounterNames.Layout.RequestMs, RenderingHostMeter.HandlerTag, "timing-ok"));
        Assert.InRange(duration.Value, 50, 5000);
        Assert.Single(recorder.For(CounterNames.Layout.RequestCount, RenderingHostMeter.HandlerTag, "timing-ok"));
        Assert.Empty(recorder.For(CounterNames.Layout.RequestErrorsCount, RenderingHostMeter.HandlerTag, "timing-ok"));
    }

    [Fact]
    public async Task Counts_an_error_when_the_response_has_errors()
    {
        using var recorder = new MeasurementRecorder();
        var inner = new FakeHandler(TimeSpan.Zero, request => new SitecoreLayoutResponse(request,
            new List<SitecoreLayoutServiceClientException> { new ItemNotFoundSitecoreLayoutServiceClientException() }));
        var handler = new TimedLayoutRequestHandler(inner, "timing-errors");

        var response = await handler.Request(new SitecoreLayoutRequest(), "timing-errors");

        Assert.True(response.HasErrors);
        Assert.Single(recorder.For(CounterNames.Layout.RequestCount, RenderingHostMeter.HandlerTag, "timing-errors"));
        var error = Assert.Single(recorder.For(CounterNames.Layout.RequestErrorsCount, RenderingHostMeter.HandlerTag, "timing-errors"));
        Assert.Equal(nameof(ItemNotFoundSitecoreLayoutServiceClientException), error.Tags[RenderingHostMeter.ErrorTypeTag]);
    }

    [Fact]
    public async Task Exceptions_propagate_and_are_counted_as_errors()
    {
        using var recorder = new MeasurementRecorder();
        var inner = new FakeHandler(TimeSpan.Zero, _ => throw new TimeoutException("boom"));
        var handler = new TimedLayoutRequestHandler(inner, "timing-throws");

        var thrown = await Assert.ThrowsAsync<TimeoutException>(() => handler.Request(new SitecoreLayoutRequest(), "timing-throws"));

        Assert.Equal("boom", thrown.Message);
        Assert.Single(recorder.For(CounterNames.Layout.RequestMs, RenderingHostMeter.HandlerTag, "timing-throws"));
        Assert.Single(recorder.For(CounterNames.Layout.RequestCount, RenderingHostMeter.HandlerTag, "timing-throws"));
        var error = Assert.Single(recorder.For(CounterNames.Layout.RequestErrorsCount, RenderingHostMeter.HandlerTag, "timing-throws"));
        Assert.Equal(nameof(TimeoutException), error.Tags[RenderingHostMeter.ErrorTypeTag]);
    }

    [Fact]
    public void Every_registered_handler_is_wrapped_exactly_once_even_when_registered_twice()
    {
        var services = new ServiceCollection();
        services.AddSitecoreLayoutService()
            .AddHandler("one", _ => new FakeHandler(TimeSpan.Zero));
        services.AddSitecoreLayoutService()
            .AddHandler("two", _ => new FakeHandler(TimeSpan.Zero));
        services.AddReigniteSitecoreRenderingHostCounters();
        services.AddReigniteSitecoreRenderingHostCounters();
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<SitecoreLayoutClientOptions>>().Value;

        Assert.Equal(new[] { "one", "two" }, options.HandlerRegistry.Keys.OrderBy(k => k));
        foreach (var (name, factory) in options.HandlerRegistry)
        {
            var timed = Assert.IsType<TimedLayoutRequestHandler>(factory(provider));
            Assert.Equal(name, timed.HandlerName);
            Assert.IsType<FakeHandler>(timed.Inner);
        }
    }

    [Fact]
    public void Post_configure_run_twice_on_the_same_options_does_not_double_wrap()
    {
        var services = new ServiceCollection();
        services.AddSitecoreLayoutService().AddHandler("again", _ => new FakeHandler(TimeSpan.Zero));
        services.AddReigniteSitecoreRenderingHostCounters();
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<SitecoreLayoutClientOptions>>().Value;

        foreach (var postConfigure in provider.GetServices<IPostConfigureOptions<SitecoreLayoutClientOptions>>())
        {
            postConfigure.PostConfigure(Options.DefaultName, options);
        }

        var timed = Assert.IsType<TimedLayoutRequestHandler>(options.HandlerRegistry["again"](provider));
        Assert.IsType<FakeHandler>(timed.Inner);
    }

    [Fact]
    public void Nothing_is_wrapped_when_disabled()
    {
        var services = new ServiceCollection();
        services.AddSitecoreLayoutService().AddHandler("off", _ => new FakeHandler(TimeSpan.Zero));
        services.AddReigniteSitecoreRenderingHostCounters(o => o.Enabled = false);
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<SitecoreLayoutClientOptions>>().Value;

        Assert.IsType<FakeHandler>(options.HandlerRegistry["off"](provider));
    }

    internal sealed class FakeHandler : ILayoutRequestHandler
    {
        private readonly TimeSpan _delay;
        private readonly Func<SitecoreLayoutRequest, SitecoreLayoutResponse> _respond;

        public FakeHandler(TimeSpan delay, Func<SitecoreLayoutRequest, SitecoreLayoutResponse>? respond = null)
        {
            _delay = delay;
            _respond = respond ?? (request => new SitecoreLayoutResponse(request));
        }

        public async Task<SitecoreLayoutResponse> Request(SitecoreLayoutRequest request, string handlerName)
        {
            if (_delay > TimeSpan.Zero)
            {
                await Task.Delay(_delay);
            }

            return _respond(request);
        }
    }
}
