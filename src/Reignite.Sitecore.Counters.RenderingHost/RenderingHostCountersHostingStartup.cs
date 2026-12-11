using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Reignite.Sitecore.Counters.RenderingHost;

[assembly: HostingStartup(typeof(RenderingHostCountersHostingStartup))]

namespace Reignite.Sitecore.Counters.RenderingHost;

/// <summary>
/// Enables the counters with no code change: set
/// <c>ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=Reignite.Sitecore.Counters.RenderingHost</c> on a host
/// that references the package. Options bind from <see cref="RenderingHostCountersOptions.ConfigurationSectionName"/>.
/// </summary>
public sealed class RenderingHostCountersHostingStartup : IHostingStartup
{
    /// <inheritdoc />
    public void Configure(IWebHostBuilder builder) =>
        builder.ConfigureServices(services => services.AddReigniteSitecoreRenderingHostCounters());
}
