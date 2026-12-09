namespace Reignite.Sitecore.Counters.RenderingHost;

/// <summary>
/// Options for the rendering-host counters. Bound from configuration section
/// <see cref="ConfigurationSectionName"/> (so a host enabled through
/// <c>ASPNETCORE_HOSTINGSTARTUPASSEMBLIES</c> can still be tuned with no code change), then from the
/// <c>configure</c> delegate passed to
/// <c>AddReigniteSitecoreRenderingHostCounters</c>.
/// </summary>
public sealed class RenderingHostCountersOptions
{
    /// <summary>The configuration section the options bind from: <c>Reignite:Sitecore:Counters:RenderingHost</c>.</summary>
    public const string ConfigurationSectionName = "Reignite:Sitecore:Counters:RenderingHost";

    /// <summary>The Experience Edge hosts measured when nothing else is configured.</summary>
    public static readonly IReadOnlyList<string> DefaultEdgeHosts = new[]
    {
        "edge-platform.sitecorecloud.io",
        "edge.sitecorecloud.io",
    };

    /// <summary>
    /// Master switch. When false nothing is wrapped, no middleware is added and no listener is
    /// started; each component logs that it was skipped. Default true.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Hosts whose outgoing HTTP requests count as Experience Edge (GraphQL) traffic. A request
    /// matches when its host equals an entry or is a subdomain of one (case-insensitive).
    /// </summary>
    /// <remarks>
    /// Configuration binding ADDS to a pre-populated list, so entries from configuration extend
    /// the defaults; to replace them, assign the list in the <c>configure</c> delegate. An empty
    /// list turns the Edge counters off (and says so in the log).
    /// </remarks>
    public IList<string> EdgeHosts { get; set; } = new List<string>(DefaultEdgeHosts);
}
