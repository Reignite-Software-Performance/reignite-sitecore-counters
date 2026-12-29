# Reignite Sitecore Counters

Performance counters for Sitecore, published as the **`Reignite.Sitecore`** EventSource (and, in the rendering-host package, a Meter named `Reignite.Sitecore.RenderingHost`). Read them with any EventListener-based collector, `dotnet-counters`, or the Reignite profiler.

| Package | Target | Runs in |
|---|---|---|
| `Reignite.Sitecore.Counters` | .NET Framework 4.6.2+ | Sitecore XP / XM 9.0 – 10.4: CM, CD, Processing, Reporting |
| `Reignite.Sitecore.Counters.RenderingHost` | .NET 8, .NET 10 | ASP.NET Core rendering hosts (headless XP/XM and XM Cloud) using the Sitecore ASP.NET Core SDK |

Free for development, testing, staging and evaluation. **Production use requires an active Reignite plan** — see [LICENSE](LICENSE) and [NOTICE](NOTICE).

Copyright (c) 2025-2027 Reignite Software Performance. All rights reserved.

## Sitecore XP / XM (`Reignite.Sitecore.Counters`)

Install the package into the web project. It adds the config patch `App_Config/Include/zzz.Reignite/Reignite.Sitecore.Counters.config` (packages.config projects get it copied on install; PackageReference projects get it as a linked item that a publish writes out). Nothing else to change. It does not reference Sitecore at runtime beyond what your site already has.

Every 10 seconds it publishes:

| Area | Counters |
|---|---|
| Caches | `cache-hit-rate`, `cache-hits-count`, `cache-misses-count`, `cache-clearings-count`, `cache-data-hit-rate`, `cache-html-hit-rate`, `cache-path-hit-rate`, `cache-registry-hit-rate`, `cache-size-bytes`, `cache-full-count` |
| Data | `data-items-accessed-count`, `data-physical-reads-count`, `data-physical-writes-count`, `data-client-reads-count` |
| Requests, renderings | `rendering-requests-count`, `rendering-request-ms`, `rendering-renderings-count`, `rendering-cache-hit-rate`, `rendering-slowest-ms` (WebForms and MVC, from Sitecore's rendering statistics) |
| Pipelines, jobs | `pipeline-executed-count`, `pipeline-aborted-count`, `pipeline-processors-count`, `jobs-executed-count`, `jobs-running-count`, `jobs-queued-count` |
| Publishing | `publishing-duration-ms`, `publishing-completed-count`, `publishing-failed-count`, `publishing-items-queued-count` |
| Event queue (every 60 s) | `eventqueue-backlog-count` (capped at 10,000), `eventqueue-lag-ms` |
| Search | `search-indexing-ms` (incremental updates), `search-rebuild-ms` (full rebuilds), `search-indexes-rebuilding-count`; with the Solr package: `search-query-ms`, `search-query-count`, `search-query-errors-count` |
| xConnect (XConnect package, 10.2+) | `xconnect-request-ms`, `xconnect-request-count`, `xconnect-request-errors-count` |
| Session state | `session-acquire-ms`, `session-release-ms` |
| Logging, events | `logging-errors-count`, `logging-warnings-count`, `events-raised-count` |

Units: `-count` is the change since the previous tick, `-ms` a mean over the tick (`rendering-slowest-ms` is the slowest rendering's average this tick), `-hit-rate` 0–100, `-bytes` a gauge. A rate or mean with nothing to measure in a tick is not written, rather than written as 0.

On .NET Framework there are no EventCounters, so each value is one event: **event id 1, payload `(string name, double value)`**.

### Settings

In the patch (override with a later patch file rather than editing it):

| Setting | Default | |
|---|---|---|
| `Reignite.Counters.Enabled` | `true` | `false` publishes nothing |
| `Reignite.Counters.IntervalSeconds` | `10` | minimum 1 |
| `Reignite.Counters.EventQueueDatabases` | `core
| `Reignite.Counters.EventQueueIntervalSeconds` | `60` | minimum 10. The event-queue probe queries SQL, so it runs on its own timer and cannot delay the other counters |

**Event queue baseline.** Sitecore saves how far a server has processed the queue only every `EventQueue.PersistStampInterval` (10 s by default). So a healthy server reads roughly ten seconds' worth of events as backlog, and `eventqueue-lag-ms` swings between 0 and about 12,000. Alert on a level that stays well above that, not on any non-zero value.\|master\|web` | databases this server lacks are skipped (and logged once) |

Session timing covers only requests that use session state. It measures the stage in which ASP.NET acquires the session (and the one in which it releases it), including lock waits. Other modules handling the same stage are included, though session state dominates. It is registered before Sitecore settings load, so turn it off with the appSetting `Reignite:Sitecore:SessionTiming` = `false`.

### Opt-in hooks (separate packages)

These live in their own packages so a site without SolrNet or xConnect never has an assembly in `bin` that cannot load.

- **`Reignite.Sitecore.Counters.Solr`** (Sitecore 9.3+; do not install on 9.0–9.2, which use SolrNet 0.4). Installing it enables Solr query timing: its patch `App_Config/Include/zzz.Reignite/Reignite.Sitecore.Counters.Solr.config` sets `solrHttpWebRequestFactory`, which **replaces** the factory Sitecore would otherwise use. If your Solr address uses `user:password@` basic auth, set `Username` / `Password` from your own secret-managed patch. If you already configure your own factory, set `InnerFactoryType` to it and it is wrapped instead of replaced.
- **`Reignite.Sitecore.Counters.XConnect`** (Sitecore 10.2+). After installing, add the appSetting `CommonWebApiClient:SendRequestHandler` = `Reignite.Sitecore.Counters.Hooks.XConnectTimingHandler, Reignite.Sitecore.Counters.XConnect`. Sitecore has one slot for this; do not enable it if your site already uses it. `xconnect-request-errors-count` counts server errors (5xx, 408, 429) from xConnect; transport failures such as timeouts never reach the handler, so they are not counted. A 404 (for example, contact not found) is not an error.

Every skipped probe and hook writes a line prefixed `[Reignite.Sitecore.Counters]` to the Sitecore log saying why.

## ASP.NET Core rendering host (`Reignite.Sitecore.Counters.RenderingHost`)

```csharp
builder.Services.AddReigniteSitecoreRenderingHostCounters();
```

or, with no code change, set `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=Reignite.Sitecore.Counters.RenderingHost`.

| Counter | |
|---|---|
| `layout-request-ms`, `layout-request-count`, `layout-request-errors-count` | every Layout Service / GraphQL layout request made through the SDK |
| `edge-request-ms`, `edge-request-count`, `edge-throttled-count` | HTTP calls to Experience Edge (429 = throttled) |
| `page-render-ms`, `page-layout-errors-count` | page time minus layout fetch time; pages whose layout came back with errors |

Each counter is published two ways. **Collect one of them, not both**, or every value is counted twice:

| Collector | Subscribe to |
|---|---|
| Reignite profiler, Application Insights 2.x, Datadog (EventCounters) | EventSource `Reignite.Sitecore` |
| OpenTelemetry, Application Insights 3.x (adds percentiles and tags) | Meter `Reignite.Sitecore.RenderingHost`, e.g. `.WithMetrics(m => m.AddMeter("Reignite.Sitecore.RenderingHost"))` |

Options (section `Reignite:Sitecore:Counters:RenderingHost` or the configure callback): `Enabled`, `EdgeHosts` (added to the defaults `edge-platform.sitecorecloud.io`, `edge.sitecorecloud.io`).

Requires `Sitecore.AspNetCore.SDK.LayoutService.Client` 0.1.4 or later.

## Design

[docs/DESIGN.md](docs/DESIGN.md) — what is measured, why, and how it was verified against the Sitecore assemblies of each version.

## Releases

Plain SemVer; each package's version lives in its csproj (`<Version>`) and is at 1.2.x or higher.
Tags are `v<semver>` and publish only the packages at that version. See [CHANGELOG.md](CHANGELOG.md)
and [docs/RELEASE.md](docs/RELEASE.md).
