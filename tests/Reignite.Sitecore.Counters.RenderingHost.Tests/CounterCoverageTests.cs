using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Diagnostics.Tracing;
using Reignite.Sitecore.Counters.RenderingHost.Telemetry;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.RenderingHost.Tests;

[Collection(TelemetryCollection.Name)]
public sealed class CounterCoverageTests
{
    [Fact]
    public async Task EventSource_publishes_exactly_the_rendering_host_counters()
    {
        _ = RenderingHostEventSource.Log;
        using var listener = new CounterNameListener();

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && listener.Names.Count < CounterNames.RenderingHostCounters.Count)
        {
            await Task.Delay(100);
        }

        // One more tick, so an unexpected EXTRA counter would have had its chance to appear.
        await Task.Delay(1200);

        Assert.Equal(
            CounterNames.RenderingHostCounters.OrderBy(n => n, StringComparer.Ordinal),
            listener.Names.Keys.OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void Meter_instruments_are_exactly_the_rendering_host_counters()
    {
        _ = RenderingHostMeter.Instance;
        var names = new ConcurrentBag<string>();
        using (var listener = new MeterListener())
        {
            listener.InstrumentPublished = (instrument, _) =>
            {
                if (ReferenceEquals(instrument.Meter, RenderingHostMeter.Instance.Meter))
                {
                    names.Add(instrument.Name);
                }
            };
            listener.Start();
        }

        Assert.Equal(
            CounterNames.RenderingHostCounters.OrderBy(n => n, StringComparer.Ordinal),
            names.OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void Meter_durations_are_histograms_in_ms_and_counts_are_counters()
    {
        var instruments = new ConcurrentBag<Instrument>();
        using (var listener = new MeterListener())
        {
            listener.InstrumentPublished = (instrument, _) =>
            {
                if (ReferenceEquals(instrument.Meter, RenderingHostMeter.Instance.Meter))
                {
                    instruments.Add(instrument);
                }
            };
            listener.Start();
        }

        foreach (var instrument in instruments)
        {
            if (instrument.Name.EndsWith("-ms", StringComparison.Ordinal))
            {
                Assert.IsType<Histogram<double>>(instrument);
                Assert.Equal("ms", instrument.Unit);
            }
            else
            {
                Assert.IsType<Counter<long>>(instrument);
            }
        }
    }

    private sealed class CounterNameListener : EventListener
    {
        public ConcurrentDictionary<string, bool> Names { get; } = new();

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == CounterNames.EventSourceName)
            {
                EnableEvents(eventSource, EventLevel.Verbose, EventKeywords.All,
                    new Dictionary<string, string?> { ["EventCounterIntervalSec"] = "1" });
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventSource.Name != CounterNames.EventSourceName || eventData.EventName != "EventCounters" || eventData.Payload is null)
            {
                return;
            }

            foreach (var item in eventData.Payload)
            {
                if (item is IDictionary<string, object?> payload && payload.TryGetValue("Name", out var name) && name is string text)
                {
                    Names[text] = true;
                }
            }
        }
    }
}
