# Reignite Sitecore Counters

Performance counters for Sitecore, published as the **`Reignite.Sitecore`** EventSource (and, on .NET 8+, a Meter of the same name). Read them with any EventListener-based collector, `dotnet-counters`, or the Reignite profiler.

| Package | Target | Runs in |
|---|---|---|
| `Reignite.Sitecore.Counters` | .NET Framework 4.6.2+ | Sitecore XP / XM 9.0 – 10.4: CM, CD, Processing, Reporting |
| `Reignite.Sitecore.Counters.RenderingHost` | .NET 8, .NET 10 | ASP.NET Core rendering hosts (headless XP/XM and XM Cloud) using the Sitecore ASP.NET Core SDK |

Free for development, testing, staging and evaluation. **Production use requires an active Reignite plan** — see [LICENSE](LICENSE) and [NOTICE](NOTICE).

## Sitecore XP / XM (`Reignite.Sitecore.Counters`)

Install the package into the web project. It adds the config patch `App_Config/Include/zzz.Reignite/Reignite.Sitecore.Counters.config` (packages.config projects get it copied on install; PackageReference projects get it as a linked item that a publish writes out). Nothing else to change. It does not reference Sitecore at runtime beyond what your site already has.

Every 10 seconds it publishes:

| Area | Counters |
|---|---|
| Caches | `cache-hit-rate`, `cache-hits-count`, `cache-misses-count`, `cache-clearings-count`, `cache-data-hit-rate`, `cache-html-hit-rate`, `cache-path-hit-rate`, `cache-registry-hit-rate`, `cache-size-bytes`, `cache-full-count` |
| Data | `data-items-accessed-count`, `data-physical-reads-count`, `data-physical-writes-count`, `data-client-reads-count` |
| Renderings | `rendering-pages-generated-count`, `rendering-renderings-count`, `rendering-cache-hit-rate`, `rendering-request-ms`, `rendering-slowest-ms` |
| Pipelines, jobs | `pipeline-executed-count`, `pipeline-aborted-count`, `pipeline-processors-count`, `jobs-executed-count`, `jobs-running-count`, `jobs-queued-count` |
| Publishing | `publishing-duration-ms`, `publishing-completed-count`, `publishing-failed-count`, `publishing-items-queued-count` |
| Event queue | `eventqueue-backlog-count`, `eventqueue-lag-ms` |
| Search | `search-indexing-ms`, `search-indexes-rebuilding-count`; opt-in: `search-query-ms`, `search-query-count`, `search-query-errors-count` |
| xConnect (opt-in, 10.2+) | `xconnect-request-ms`, `xconnect-request-count`, `xconnect-request-errors-count` |
| Session state | `session-acquire-ms`, `session-release-ms` |
| Logging, events | `logging-errors-count`, `logging-warnings-count`, `events-raised-count` |

Units: `-count` is the change since the previous tick, `-ms` a mean over the tick (`rendering-slowest-ms` is the slowest rendering's average), `-hit-rate` 0–100, `-bytes` a gauge. A rate or mean with nothing to measure in a tick is not written, rather than written as 0.

On .NET Framework there are no EventCounters, so each value is one event: **event id 1, payload `(string name, double value)`**.

### Settings

In the patch (override with a later patch file rather than editing it):

| Setting | Default | |
|---|---|---|
| `Reignite.Counters.Enabled` | `true` | `false` publishes nothing |
| `Reignite.Counters.IntervalSeconds` | `10` | minimum 1 |
| `Reignite.Counters.EventQueueDatabases` | `core\|master\|web` | databases this server lacks are skipped (and logged once) |

Session timing is registered before Sitecore settings load; turn it off with the appSetting `Reignite:Sitecore:SessionTiming` = `false`.

### Opt-in hooks

- **Solr query timing** (Sitecore 9.3+): rename `Reignite.Sitecore.Counters.Solr.config.disabled` to `.config`. It replaces Sitecore's Solr request factory; if your Solr address uses `user:password@` basic auth, set `Username` / `Password` in that patch.
- **xConnect call timing** (Sitecore 10.2+): add the appSetting `CommonWebApiClient:SendRequestHandler` = `Reignite.Sitecore.Counters.Hooks.XConnectTimingHandler, Reignite.Sitecore.Counters`. Sitecore has one slot for this; do not enable it if your site already uses it.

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

Options (section `Reignite:Sitecore:Counters:RenderingHost` or the configure callback): `Enabled`, `EdgeHosts` (added to the defaults `edge-platform.sitecorecloud.io`, `edge.sitecorecloud.io`).

Requires `Sitecore.AspNetCore.SDK.LayoutService.Client` 0.1.4 or later.

## Design

[docs/DESIGN.md](docs/DESIGN.md) — what is measured, why, and how it was verified against the Sitecore assemblies of each version.
