using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Configuration;
using Sitecore.AspNetCore.SDK.LayoutService.Client.Interfaces;

namespace Reignite.Sitecore.Counters.RenderingHost.Layout;

/// <summary>
/// Wraps every entry of <see cref="SitecoreLayoutClientOptions.HandlerRegistry"/> with a
/// <see cref="TimedLayoutRequestHandler"/>. Runs as a POST-configure, so it sees every handler the
/// host registered (the SDK's <c>AddHandler</c>/<c>AddHttpHandler</c>/<c>AddGraphQLHandler</c> all
/// write the registry from <c>Configure</c>), whatever order the registrations ran in.
/// Idempotent: an entry already wrapped is left alone, so a second registration cannot double-count.
/// </summary>
internal sealed class LayoutHandlerTimingPostConfigure : IPostConfigureOptions<SitecoreLayoutClientOptions>
{
    private readonly IOptions<RenderingHostCountersOptions> _options;
    private readonly ILogger<LayoutHandlerTimingPostConfigure> _logger;

    public LayoutHandlerTimingPostConfigure(IOptions<RenderingHostCountersOptions> options, ILogger<LayoutHandlerTimingPostConfigure> logger)
    {
        _options = options;
        _logger = logger;
    }

    public void PostConfigure(string? name, SitecoreLayoutClientOptions options)
    {
        if (!_options.Value.Enabled)
        {
            _logger.LogInformation("Reignite.Sitecore: rendering-host counters are disabled (Enabled=false); Layout Service handlers are not timed.");
            return;
        }

        var registry = options.HandlerRegistry;
        if (registry is null || registry.Count == 0)
        {
            _logger.LogWarning("Reignite.Sitecore: SitecoreLayoutClientOptions.HandlerRegistry is empty; no Layout Service handler to time, layout-request-* will stay at zero.");
            return;
        }

        var wrapped = new List<string>();
        foreach (var handlerName in registry.Keys.ToList())
        {
            var factory = registry[handlerName];
            if (factory is null)
            {
                _logger.LogWarning("Reignite.Sitecore: Layout Service handler '{Handler}' has a null factory; not timed.", handlerName);
                continue;
            }

            if (TimedHandlerFactory.IsWrapped(factory))
            {
                _logger.LogDebug("Reignite.Sitecore: Layout Service handler '{Handler}' is already timed; not wrapped again.", handlerName);
                continue;
            }

            registry[handlerName] = new TimedHandlerFactory(handlerName, factory).Create;
            wrapped.Add(handlerName);
        }

        if (wrapped.Count > 0)
        {
            _logger.LogInformation("Reignite.Sitecore: timing Layout Service handler(s) {Handlers}.", string.Join(", ", wrapped));
        }
    }

    /// <summary>The replacement registry entry. Its type is the double-wrap marker.</summary>
    internal sealed class TimedHandlerFactory
    {
        private readonly string _handlerName;
        private readonly Func<IServiceProvider, ILayoutRequestHandler> _inner;

        public TimedHandlerFactory(string handlerName, Func<IServiceProvider, ILayoutRequestHandler> inner)
        {
            _handlerName = handlerName;
            _inner = inner;
        }

        public static bool IsWrapped(Func<IServiceProvider, ILayoutRequestHandler> factory) =>
            factory.Target is TimedHandlerFactory;

        public ILayoutRequestHandler Create(IServiceProvider services)
        {
            var handler = _inner(services);
            if (handler is TimedLayoutRequestHandler)
            {
                return handler;
            }

            return new TimedLayoutRequestHandler(
                handler,
                _handlerName,
                services.GetService<IHttpContextAccessor>(),
                services.GetService<ILogger<TimedLayoutRequestHandler>>());
        }
    }
}
