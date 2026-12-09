using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Reignite.Sitecore.Counters.Telemetry;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Extensions;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Interfaces;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Request;

namespace Reignite.Sitecore.Counters.RenderingHost.Tests;

/// <summary>
/// A real rendering host in-process: the SDK's layout client with its stock HTTP handler, pointed
/// at a stub Layout Service, and a page endpoint that fetches layout then "renders".
/// </summary>
[Collection(TelemetryCollection.Name)]
public sealed class RenderingHostIntegrationTests
{
    private static readonly TimeSpan LayoutDelay = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan RenderDelay = TimeSpan.FromMilliseconds(60);

    private static async Task<WebApplication> StartHost(HttpStatusCode layoutStatus, bool enabled = true)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSitecoreLayoutService()
            .AddHttpHandler("stub-rest", _ => new HttpClient(new StubLayoutService(layoutStatus))
            {
                BaseAddress = new Uri("http://layout.test/sitecore/api/layout/render/jss"),
            })
            .AsDefaultHandler();
        builder.Services.AddReigniteSitecoreRenderingHostCounters(o => o.Enabled = enabled);

        var app = builder.Build();
        app.MapGet("/page", async (ISitecoreLayoutClient client) =>
        {
            var layout = await client.Request(new SitecoreLayoutRequest().Path("/home"));
            await Task.Delay(RenderDelay);
            return Results.Text(layout.HasErrors ? "layout error page" : "rendered");
        });
        app.MapGet("/asset.css", () => Results.Text("body{}", "text/css"));
        await app.StartAsync();
        return app;
    }

    [Fact]
    public async Task A_page_records_layout_request_and_render_time_without_the_layout_time()
    {
        await using var app = await StartHost(HttpStatusCode.OK);
        using var recorder = new MeasurementRecorder();
        using var client = app.GetTestClient();

        var body = await client.GetStringAsync("/page");

        Assert.Equal("rendered", body);
        var layoutMs = Assert.Single(recorder.For(CounterNames.Layout.RequestMs, "handler", "stub-rest"));
        Assert.True(layoutMs.Value >= LayoutDelay.TotalMilliseconds - 15, $"layout {layoutMs.Value} ms");
        Assert.Single(recorder.For(CounterNames.Layout.RequestCount, "handler", "stub-rest"));
        Assert.Empty(recorder.For(CounterNames.Layout.RequestErrorsCount));

        var renderMs = Assert.Single(recorder.For(CounterNames.Page.RenderMs));
        Assert.True(renderMs.Value >= RenderDelay.TotalMilliseconds - 15, $"render {renderMs.Value} ms");
        // The layout fetch was subtracted: render time is well below layout + render.
        Assert.True(renderMs.Value < RenderDelay.TotalMilliseconds + LayoutDelay.TotalMilliseconds - 30, $"render {renderMs.Value} ms");
        Assert.Empty(recorder.For(CounterNames.Page.LayoutErrorsCount));
    }

    [Fact]
    public async Task A_layout_error_is_counted_on_the_request_and_on_the_page()
    {
        await using var app = await StartHost(HttpStatusCode.InternalServerError);
        using var recorder = new MeasurementRecorder();
        using var client = app.GetTestClient();

        var body = await client.GetStringAsync("/page");

        Assert.Equal("layout error page", body);
        Assert.Single(recorder.For(CounterNames.Layout.RequestErrorsCount, "handler", "stub-rest"));
        Assert.Single(recorder.For(CounterNames.Page.RenderMs));
        Assert.Single(recorder.For(CounterNames.Page.LayoutErrorsCount));
    }

    [Fact]
    public async Task A_request_without_a_layout_call_is_not_a_page()
    {
        await using var app = await StartHost(HttpStatusCode.OK);
        using var recorder = new MeasurementRecorder();
        using var client = app.GetTestClient();

        await client.GetStringAsync("/asset.css");

        Assert.Empty(recorder.For(CounterNames.Page.RenderMs));
        Assert.Empty(recorder.For(CounterNames.Layout.RequestCount));
    }

    [Fact]
    public async Task Nothing_is_recorded_when_disabled()
    {
        await using var app = await StartHost(HttpStatusCode.OK, enabled: false);
        using var recorder = new MeasurementRecorder();
        using var client = app.GetTestClient();

        Assert.Equal("rendered", await client.GetStringAsync("/page"));

        Assert.Empty(recorder.Measurements);
    }

    [Fact]
    public async Task The_hosting_startup_enables_the_counters_with_no_code_change()
    {
        // The same host-configuration key ASPNETCORE_HOSTINGSTARTUPASSEMBLIES sets; WebApplicationBuilder
        // reads it once, at construction, so it is passed the way the environment would pass it.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = new[] { $"--{WebHostDefaults.HostingStartupAssembliesKey}={typeof(RenderingHostCountersHostingStartup).Assembly.GetName().Name}" },
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddSitecoreLayoutService()
            .AddHttpHandler("stub-startup", _ => new HttpClient(new StubLayoutService(HttpStatusCode.OK))
            {
                BaseAddress = new Uri("http://layout.test/sitecore/api/layout/render/jss"),
            })
            .AsDefaultHandler();
        await using var app = builder.Build();
        app.MapGet("/page", async (ISitecoreLayoutClient client) =>
        {
            await client.Request(new SitecoreLayoutRequest().Path("/home"));
            return Results.Text("rendered");
        });
        await app.StartAsync();
        using var recorder = new MeasurementRecorder();
        using var client = app.GetTestClient();

        await client.GetStringAsync("/page");

        Assert.Single(recorder.For(CounterNames.Layout.RequestCount, "handler", "stub-startup"));
        Assert.Single(recorder.For(CounterNames.Page.RenderMs));
    }

    private sealed class StubLayoutService : HttpMessageHandler
    {
        private const string Layout = """
            {"sitecore":{"context":{"pageEditing":false,"site":{"name":"test"},"language":"en"},
             "route":{"name":"home","displayName":"Home","fields":{},"placeholders":{}}}}
            """;

        private readonly HttpStatusCode _status;

        public StubLayoutService(HttpStatusCode status) => _status = status;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(LayoutDelay, cancellationToken);
            return new HttpResponseMessage(_status)
            {
                RequestMessage = request,
                Content = new StringContent(_status == HttpStatusCode.OK ? Layout : "{}", Encoding.UTF8, "application/json"),
            };
        }
    }
}
