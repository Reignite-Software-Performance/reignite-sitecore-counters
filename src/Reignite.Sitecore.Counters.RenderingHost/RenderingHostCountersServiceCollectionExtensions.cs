using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Reignite.Sitecore.Counters.RenderingHost;
using Reignite.Sitecore.Counters.RenderingHost.Edge;
using Reignite.Sitecore.Counters.RenderingHost.Layout;
using Reignite.Sitecore.Counters.RenderingHost.Page;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Configuration;

// The conventional namespace for IServiceCollection extensions, so no extra using is needed.
namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the Reignite Sitecore rendering-host counters.</summary>
public static class RenderingHostCountersServiceCollectionExtensions
{
    /// <summary>
    /// Adds the rendering-host counters: Layout Service handler timing, Experience Edge timing,
    /// and the page render / layout split. Safe to call more than once (and alongside the hosting
    /// startup): services are registered once, every <paramref name="configure"/> is applied.
    /// </summary>
    public static IServiceCollection AddReigniteSitecoreRenderingHostCounters(
        this IServiceCollection services,
        Action<RenderingHostCountersOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (!services.Any(d => d.ServiceType == typeof(RenderingHostCountersMarker)))
        {
            services.AddSingleton<RenderingHostCountersMarker>();
            services.AddOptions();
            services.AddLogging();

            // Configuration first, so a code delegate (registered after) wins. IConfiguration is
            // optional: a bare ServiceCollection has none.
            services.AddSingleton<IConfigureOptions<RenderingHostCountersOptions>>(sp =>
                new ConfigureNamedOptions<RenderingHostCountersOptions>(Options.Options.DefaultName, options =>
                    sp.GetService<IConfiguration>()?.GetSection(RenderingHostCountersOptions.ConfigurationSectionName).Bind(options)));

            services.AddHttpContextAccessor();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<SitecoreLayoutClientOptions>, LayoutHandlerTimingPostConfigure>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IStartupFilter, PageTimingStartupFilter>());
            services.AddHostedService<EdgeRequestListener>();
        }

        if (configure is not null)
        {
            services.Configure(configure);
        }

        return services;
    }

    private sealed class RenderingHostCountersMarker
    {
    }
}
