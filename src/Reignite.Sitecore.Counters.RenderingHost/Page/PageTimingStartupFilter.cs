using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Reignite.Sitecore.Counters.RenderingHost.Page;

/// <summary>Puts <see cref="PageTimingMiddleware"/> at the front of the host's pipeline.</summary>
internal sealed class PageTimingStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        var services = app.ApplicationServices;
        if (services.GetRequiredService<IOptions<RenderingHostCountersOptions>>().Value.Enabled)
        {
            app.UseMiddleware<PageTimingMiddleware>();
        }
        else
        {
            services.GetService<ILoggerFactory>()?.CreateLogger<PageTimingStartupFilter>().LogInformation(
                "Reignite.Sitecore: rendering-host counters are disabled (Enabled=false); page timing middleware not added.");
        }

        next(app);
    };
}
