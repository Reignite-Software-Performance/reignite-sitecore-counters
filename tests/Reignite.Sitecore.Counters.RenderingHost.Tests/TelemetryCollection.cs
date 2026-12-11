namespace Reignite.Sitecore.Counters.RenderingHost.Tests;

/// <summary>
/// The EventSource and Meter are process-wide, and page-render-ms carries no tag a test could
/// filter on, so every test that observes measurements runs in this one serial collection.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TelemetryCollection
{
    public const string Name = "Telemetry";
}
