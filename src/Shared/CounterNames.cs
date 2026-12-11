using System.Collections.Generic;

namespace Reignite.Sitecore.Counters.Telemetry
{
    /// <summary>
    /// Every name this repository publishes, and the only place any of them is spelled.
    /// </summary>
    /// <remarks>
    /// Follows the .NET counter convention the Reignite Optimizely packages adopted: the vendor and
    /// product are named once, in the source (<c>Reignite.Sitecore</c>), and counters are lowercase
    /// kebab-case with an area prefix and a unit suffix. A collector displays them as
    /// <c>Reignite.Sitecore:cache-hit-rate</c>.
    /// <para>Units: <c>-count</c> is the delta since the previous collection tick; <c>-ms</c> is a
    /// mean over the tick (<see cref="Rendering.SlowestMs"/> is a maximum); <c>-hit-rate</c> is 0 to
    /// 100 over the tick; <c>-bytes</c> is a gauge.</para>
    /// <para>Linked into both packages. Each package publishes only its own list
    /// (<see cref="Platform"/> or <see cref="RenderingHostCounters"/>); tests enforce that every name
    /// here is published by exactly one of them and that every published name is listed here.</para>
    /// </remarks>
    internal static class CounterNames
    {
        /// <summary>The EventSource name. Collectors match it exactly.</summary>
        public const string EventSourceName = "Reignite.Sitecore";

        /// <summary>
        /// The rendering host's Meter name: deliberately NOT the EventSource name. Both carry the same
        /// counters, and a tool that subscribes by name to either kind (dotnet-counters does) would
        /// otherwise collect every value twice.
        /// </summary>
        public const string MeterName = EventSourceName + ".RenderingHost";

        public static class Cache
        {
            private const string Prefix = "cache-";
            public const string HitRate = Prefix + "hit-rate";
            public const string HitsCount = Prefix + "hits-count";
            public const string MissesCount = Prefix + "misses-count";
            public const string ClearingsCount = Prefix + "clearings-count";
            public const string DataHitRate = Prefix + "data-hit-rate";
            public const string HtmlHitRate = Prefix + "html-hit-rate";
            public const string PathHitRate = Prefix + "path-hit-rate";
            public const string RegistryHitRate = Prefix + "registry-hit-rate";
            public const string SizeBytes = Prefix + "size-bytes";
            public const string FullCount = Prefix + "full-count";
        }

        public static class Data
        {
            private const string Prefix = "data-";
            public const string ItemsAccessedCount = Prefix + "items-accessed-count";
            public const string PhysicalReadsCount = Prefix + "physical-reads-count";
            public const string PhysicalWritesCount = Prefix + "physical-writes-count";
            public const string ClientReadsCount = Prefix + "client-reads-count";
        }

        public static class Rendering
        {
            private const string Prefix = "rendering-";
            /// <summary>Requests handled by Sitecore this tick (all of them, including the CM shell).</summary>
            public const string RequestsCount = Prefix + "requests-count";
            public const string RenderingsCount = Prefix + "renderings-count";
            public const string CacheHitRate = Prefix + "cache-hit-rate";
            public const string RequestMs = Prefix + "request-ms";
            public const string SlowestMs = Prefix + "slowest-ms";
        }

        public static class Pipeline
        {
            private const string Prefix = "pipeline-";
            public const string ExecutedCount = Prefix + "executed-count";
            public const string AbortedCount = Prefix + "aborted-count";
            public const string ProcessorsCount = Prefix + "processors-count";
        }

        public static class Jobs
        {
            private const string Prefix = "jobs-";
            public const string ExecutedCount = Prefix + "executed-count";
            public const string RunningCount = Prefix + "running-count";
            public const string QueuedCount = Prefix + "queued-count";
        }

        public static class Publishing
        {
            private const string Prefix = "publishing-";
            public const string DurationMs = Prefix + "duration-ms";
            public const string CompletedCount = Prefix + "completed-count";
            public const string FailedCount = Prefix + "failed-count";
            public const string ItemsQueuedCount = Prefix + "items-queued-count";
        }

        public static class EventQueue
        {
            private const string Prefix = "eventqueue-";
            public const string BacklogCount = Prefix + "backlog-count";
            public const string LagMs = Prefix + "lag-ms";
        }

        public static class Events
        {
            private const string Prefix = "events-";
            public const string RaisedCount = Prefix + "raised-count";
        }

        public static class Search
        {
            private const string Prefix = "search-";
            public const string QueryMs = Prefix + "query-ms";
            public const string QueryCount = Prefix + "query-count";
            public const string QueryErrorsCount = Prefix + "query-errors-count";
            /// <summary>Mean incremental index update time (full rebuilds are <see cref="RebuildMs"/>).</summary>
            public const string IndexingMs = Prefix + "indexing-ms";
            /// <summary>Mean full index rebuild time, for rebuilds that finished this tick.</summary>
            public const string RebuildMs = Prefix + "rebuild-ms";
            public const string IndexesRebuildingCount = Prefix + "indexes-rebuilding-count";
        }

        public static class XConnect
        {
            private const string Prefix = "xconnect-";
            public const string RequestMs = Prefix + "request-ms";
            public const string RequestCount = Prefix + "request-count";
            public const string RequestErrorsCount = Prefix + "request-errors-count";
        }

        public static class Session
        {
            private const string Prefix = "session-";
            public const string AcquireMs = Prefix + "acquire-ms";
            public const string ReleaseMs = Prefix + "release-ms";
        }

        public static class Logging
        {
            private const string Prefix = "logging-";
            public const string ErrorsCount = Prefix + "errors-count";
            public const string WarningsCount = Prefix + "warnings-count";
        }

        public static class Layout
        {
            private const string Prefix = "layout-";
            public const string RequestMs = Prefix + "request-ms";
            public const string RequestCount = Prefix + "request-count";
            public const string RequestErrorsCount = Prefix + "request-errors-count";
        }

        public static class Edge
        {
            private const string Prefix = "edge-";
            public const string RequestMs = Prefix + "request-ms";
            public const string RequestCount = Prefix + "request-count";
            public const string ThrottledCount = Prefix + "throttled-count";
        }

        public static class Page
        {
            private const string Prefix = "page-";
            public const string RenderMs = Prefix + "render-ms";
            public const string LayoutErrorsCount = Prefix + "layout-errors-count";
        }

        /// <summary>Area prefixes. A new area must be added here and to the naming tests.</summary>
        public static readonly IReadOnlyList<string> AreaPrefixes = new[]
        {
            "cache-", "data-", "rendering-", "pipeline-", "jobs-", "publishing-", "eventqueue-",
            "events-", "search-", "xconnect-", "session-", "logging-", "layout-", "edge-", "page-",
        };

        /// <summary>Counters published by <c>Reignite.Sitecore.Counters</c> (CM / CD, .NET Framework).</summary>
        public static readonly IReadOnlyList<string> Platform = new[]
        {
            Cache.HitRate, Cache.HitsCount, Cache.MissesCount, Cache.ClearingsCount,
            Cache.DataHitRate, Cache.HtmlHitRate, Cache.PathHitRate, Cache.RegistryHitRate,
            Cache.SizeBytes, Cache.FullCount,
            Data.ItemsAccessedCount, Data.PhysicalReadsCount, Data.PhysicalWritesCount, Data.ClientReadsCount,
            Rendering.RequestsCount, Rendering.RenderingsCount, Rendering.CacheHitRate,
            Rendering.RequestMs, Rendering.SlowestMs,
            Pipeline.ExecutedCount, Pipeline.AbortedCount, Pipeline.ProcessorsCount,
            Jobs.ExecutedCount, Jobs.RunningCount, Jobs.QueuedCount,
            Publishing.DurationMs, Publishing.CompletedCount, Publishing.FailedCount, Publishing.ItemsQueuedCount,
            EventQueue.BacklogCount, EventQueue.LagMs,
            Events.RaisedCount,
            Search.QueryMs, Search.QueryCount, Search.QueryErrorsCount, Search.IndexingMs, Search.RebuildMs, Search.IndexesRebuildingCount,
            XConnect.RequestMs, XConnect.RequestCount, XConnect.RequestErrorsCount,
            Session.AcquireMs, Session.ReleaseMs,
            Logging.ErrorsCount, Logging.WarningsCount,
        };

        /// <summary>Counters published by <c>Reignite.Sitecore.Counters.RenderingHost</c> (ASP.NET Core).</summary>
        public static readonly IReadOnlyList<string> RenderingHostCounters = new[]
        {
            Layout.RequestMs, Layout.RequestCount, Layout.RequestErrorsCount,
            Edge.RequestMs, Edge.RequestCount, Edge.ThrottledCount,
            Page.RenderMs, Page.LayoutErrorsCount,
        };
    }
}
