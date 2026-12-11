using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Reignite.Sitecore.Counters.RenderingHost.Telemetry;

namespace Reignite.Sitecore.Counters.RenderingHost.Tests;

/// <summary>Captures every measurement on the Reignite.Sitecore meter while alive.</summary>
internal sealed class MeasurementRecorder : IDisposable
{
    private readonly MeterListener _listener = new();

    public MeasurementRecorder()
    {
        _ = RenderingHostMeter.Instance;
        _listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == RenderingHostMeter.MeterName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<double>((i, v, t, _) => Add(i, v, t));
        _listener.SetMeasurementEventCallback<long>((i, v, t, _) => Add(i, v, t));
        _listener.Start();
    }

    public ConcurrentQueue<Measurement> Measurements { get; } = new();

    public IReadOnlyList<Measurement> For(string name) => Measurements.Where(m => m.Name == name).ToList();

    public IReadOnlyList<Measurement> For(string name, string tag, object? value) =>
        Measurements.Where(m => m.Name == name && m.Tags.TryGetValue(tag, out var v) && Equals(v, value)).ToList();

    private void Add(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var dict = new Dictionary<string, object?>();
        foreach (var tag in tags)
        {
            dict[tag.Key] = tag.Value;
        }

        Measurements.Enqueue(new Measurement(instrument.Name, value, dict));
    }

    public void Dispose() => _listener.Dispose();

    internal sealed record Measurement(string Name, double Value, IReadOnlyDictionary<string, object?> Tags);
}
