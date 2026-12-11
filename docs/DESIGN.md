# Design: Reignite Sitecore Counters

Findings verified against decompiled Sitecore packages are marked **[V]**; unverified claims **[U]**.

## 2. .NET Framework 4.8 (XP/XM 9.x and 10.x, CM, CD, PaaS)

This section was verified by decompiling Sitecore.Kernel 9.0.180604, 9.3, 10.0 and 10.4, plus ContentSearch, SolrProvider, Mvc, Xdb.Common.Web, SessionProvider and Publishing.Service. No Sitecore code was executed.

### 2.1 Roles

| Role | Runtime | Can our package run in it? |
|---|---|---|
| CM, CD | ASP.NET on .NET Framework: net462 (9.0), net471 (9.1 to 9.3), net48 (10.x) [V] | **Yes. Primary target.** |
| Processing, Reporting (9.x) | ASP.NET on .NET Framework [U] | Yes. Same package. |
| xConnect Collection/Search, Marketing Automation, Reference Data, Cortex | .NET Framework web apps and jobs [U] | Possibly, but there's no Sitecore.Kernel there, so we'd need a separate thin build. Deferred. |
| Identity Server, Publishing Service host | .NET Core / .NET (Sitecore Host) [V] | No. A plugin is needed (section 3). |

XM has only CM, CD and Identity.

### 2.2 Candidate metrics: verdicts

| Candidate | Verdict | Source to read or hook |
|---|---|---|
| Caches: hits and misses | **Confirmed, global and per cache type only** [V] | `Sitecore.Diagnostics.PerformanceCounters.CachingCount`. Covers Cache, Data, Html, Path, Registry, ViewState and Xsl, with Hits, Misses and Clearings for each. **There are no per-cache-instance hits or misses.** |
| Caches: size, max, count | **Confirmed, per cache** [V] | `CacheManager.GetAllCaches()` returns `ICacheInfo` (Name, Count, Size, MaxSize, RemainingSpace). Identical from 9.0 to 10.4. |
| `DataCount` reads | **Confirmed** [V] | `DataCount.DataItemsAccessed`, `DataPhysicalReads` and `DataPhysicalWrites`, `DataClientDataReads`. |
| Built-in Sitecore counters | **Confirmed, and the richest source** [V] | `CachingCount`, `DataCount`, `JobsCount`, `PresentationCount`, `SystemCount` and `SecurityCount`. `AmountPerSecondCounter.Value` is a cumulative long. **It keeps counting in memory even when `Counters.Enabled=false` or the Windows counter categories aren't installed.** That makes it PaaS-safe. Updates aren't atomic, so expect slight under-counting. |
| Rendering statistics (stats.aspx) | **Confirmed** [V] | `Sitecore.Diagnostics.Statistics.RenderingStatistics` gives `RenderingData` per rendering: count, cache hit ratio, avg/max/total time, items accessed. `RequestCount` and `RequestTime` are also available. On by default (`Statistics.CollectRenderingData`). |
| Pipeline/processor timings | **Confirmed, but off by default** [V] | `ProfilerApi.GetPipelineProfilingSnapshot()`. Needs `Pipelines.Profiling.Enabled=true` and a restart, and adds overhead. We read it **only if it's already on**. Pipeline executed/aborted counts come from `JobsCount`, which is always available. |
| Jobs | **Confirmed, with the one API break** [V] | `JobManager.GetJobs()` returns `Job[]` in 9.0 and 9.1, and `BaseJob[]` from 9.2. Read it via reflection. `JobsCount.JobsJobsExecuted` needs no reflection. |
| Publishing | **Confirmed** [V] | The `publish:begin`, `publish:end` and `publish:fail` events give duration and failures. `JobsCount.PublishingItemsQueued` is also available. `PublishManager.GetPublishQueue*` hits SQL, so we avoid it. |
| EventQueue backlog (CD) | **Confirmed, but needs computing** [V] | `IEventQueue.GetQueuedEventCount()` is the **total number of rows, not the backlog**. The backlog is the last event's stamp minus this server's processed stamp, which is the PropertyStore key `EQStamp_<InstanceName>`. Lag is the time since that last event was created. One cheap query per tick. |
| ContentSearch/Solr query timing | **Confirmed hook, with no built-in timing** [V] | Decorate `solrHttpWebRequestFactory` in a config patch. It exists in 9.0 to 10.4, but the SolrNet version differs (0.4 in 9.0, 1.0.x from 9.3). In 9.3+, configuring it replaces the built-in basic-auth factory, so we have to chain it. Index state comes from `IndexCustodian.IsRebuilding` and the `indexing:start`/`indexing:end` events. |
| xConnect client timing | **Confirmed on 10.2+ only** [V] | `ISendRequestHandler.PostHandle(response, duration)`, registered through the appSetting `CommonWebApiClient:SendRequestHandler`. **It's a single slot**, so it clashes with a customer's own handler, and must be opt-in. Before 10.2 there's no hook. |
| Session state | **Refuted as a Sitecore API** [V] | Provider counters exist but are unused. Use a generic `IHttpModule` that times AcquireRequestState and ReleaseRequestState. |
| Experience Analytics / xDB processing pool | Out of process (Processing role) [U] | Deferred. |

### 2.3 Hook mechanics and version span

- **One build covers 9.0 to 10.4** [V]:
  - Sitecore assemblies are **not strong-named**, so moving from AssemblyVersion 11.1.0.0 (9.0) to 19.0.0.0 (10.4) doesn't stop the package loading, and needs no binding redirects.
  - The real risk is a missing method at call time. Known cases: `JobManager.GetJobs` (reflection), `Statistics.AddPipelineTiming` (never call it), and non-generic `CacheManager.FindCacheByName` (never call it).
- **Compile floor:** Sitecore.Kernel **9.0.180604**, built as **net462**, because 9.0 sites run net462.
  - Version-gated features (xConnect 10.2+, the SolrNet 0.4 vs 1.0 differences) are detected at runtime and logged when skipped.
- **Registration:** a config patch, `App_Config/Include/zzz.Reignite/Reignite.Sitecore.Counters.config`, adds:
  - an **`initialize` pipeline processor** that starts the collector;
  - event handlers;
  - the Solr factory decorator.
  
  We **avoid `IServicesConfigurator`**: it depends on the host's binding redirects for Microsoft.Extensions.DependencyInjection, which is v1.0 in 9.0, v2.1 in 9.3 and 10.0, and v7.0 in 10.4.
  - PackageReference does not copy content into `App_Config`. A `build/*.targets` copies the patch at build/publish time, the same way the Optimizely `.targets` works. It's also documented for manual copy.
- **Collection tick:** our own `Timer`, default 10 s, adjustable through a Sitecore setting. The healthMonitor pipeline (default 10 min) is too coarse.
- **Licence:** packages from 9.3 on require Sitecore licence acceptance to restore. We reference the 9.0 floor with `PrivateAssets=all`, so **Sitecore isn't a nuspec dependency** and nothing of Sitecore's is redistributed. Customers already have Sitecore.

## 3. .NET Core pieces

### 3.1 ASP.NET Core rendering host (headless XP/XM, and XM Cloud)

| Line | Packages | Target framework | Status |
|---|---|---|---|
| Legacy | `Sitecore.LayoutService.Client` / `Sitecore.AspNet.RenderingEngine` 20.1.1, 21.0.11 | net6.0 | Frozen; no further updates [V] |
| Legacy, older | 14.0.1 to 19.0.2 | netcoreapp3.1 | Runtime out of support; skip |
| Current | `Sitecore.AspNetCore.SDK.*` 0.1.4 (nuget.org, open source) | net8.0 | Pre-1.0. A net10.0 build is on GitHub main, not yet released [V] |

Built-in telemetry: none. No ActivitySource, Meter, DiagnosticListener or OpenTelemetry code in either line [V].

Hook points, ranked:
1. **`IPostConfigureOptions<SitecoreLayoutClientOptions>`.** It wraps every entry in `HandlerRegistry` with a timing decorator [V].
   - It covers REST Layout Service and GraphQL handlers, per handler name.
   - It gives duration, success or failure, error type and status code, and site, language and route.
   - The interface name is the same on both lines, but the namespaces differ, so it needs one adapter per line.
2. **The runtime `System.Net.Http` meter (.NET 8+), filtered by Edge or CM host.**
   - This is required for GraphQL / Experience Edge: `GraphQLHttpClient` creates its own `HttpClient` and **bypasses `IHttpClientFactory`** [V].
3. **A `DelegatingHandler` on factory clients**, added through `ConfigureHttpClientDefaults`. It gives REST payload bytes and cache headers.
4. **An `IStartupFilter`.** It splits page time into layout fetch vs render, and counts pages served with layout errors.

### 3.2 Identity Server

| Version | Target framework | Underlying library | Paired with |
|---|---|---|---|
| 6.0 | netcoreapp3.1 | — | 10.2 era |
| 7.x | net6.0 | — | 10.3 / 10.4 |
| 8.0 | net8.0 | Duende 7.0.8 | 10.4.1 |
| 9.0.7 | net10.0 | Duende 7.4.6 | 10.3 to 10.5 |

All rows [V].

- Identity Server 8.0+ already emits the `Duende.IdentityServer` meter: token issuance, token-service operations, secret validation [V].
- It can be hooked through a Sitecore Host plugin folder (`Sitecore.Plugin.manifest` plus a `ConfigureSitecore` class) [V].
- Low traffic and authentication-only, so low priority.

### 3.3 Other pieces
- **xConnect in 10.x:** still .NET Framework on IIS [V]. Covered in section 2.
- **Publishing Service:** .NET Core 4.x to 6.0, .NET 6 from 7.0. It is a Sitecore Host app, so plugin hosting is presumed [U]. Its packages are not on the public feed.
- **Horizon:** a .NET Core 3.1 host in 10.1/10.2, since replaced by Pages. Not targeted.

### 3.4 XM Cloud
- The CM is SaaS; we cannot install into it.
- ASP.NET Core rendering hosts are customer-hosted (for example on App Service) [V]. Our rendering-host package applies there, measuring Edge GraphQL latency, errors and 429s, and layout vs render time.
- Nothing about the CM, publishing to Edge, or Edge internals is visible.

## 4. Recommendation

### 4.1 Packages (one repo, independent packages, a shared version)

| Package | Target framework | Hosts | Depends on Sitecore? |
|---|---|---|---|
| `Reignite.Sitecore.Counters` | net462 (runs on 4.6.2 to 4.8.1) | CM, CD, Processing, Reporting on 9.0 to 10.4 | Compile-only (`PrivateAssets=all`) |
| `Reignite.Sitecore.Counters.RenderingHost` | net8.0;net10.0 | ASP.NET Core rendering host, including XM Cloud headless | A normal dependency on `Sitecore.AspNetCore.SDK.LayoutService.Client` >= 0.1.4, so a host on an older SDK cannot install it and fail at runtime |
| `.RenderingHost.Legacy` (SDK 20/21, net6.0) | — | Deferred until a customer needs it | — |
| `.Identity` | — | Deferred | — |

### 4.2 Telemetry contract

- **EventSource / Meter name:** `Reignite.Sitecore`. Both packages use it; they run in different processes.
- **net462:** raw `WriteEventCore` metric events, one per counter per tick, carrying name and value, the same as the Optimizely V11 bridge.
- **net8/net10:** EventCounters (`Reignite.Sitecore`) plus a Meter (`Reignite.Sitecore.RenderingHost`). Unlike Optimizely V12/V13 the two names differ, so one subscription never collects a counter twice.
- **Units:**
  - `-count` is the delta since the previous tick.
  - `-ms` is a mean over the tick, or a max where noted.
  - `-hit-rate` is 0 to 100 over the tick.
  - Gauges carry no suffix beyond their unit.

**`Reignite.Sitecore.Counters` (CM/CD), 1.0:**

| Area | Counter | Source |
|---|---|---|
| `cache-` | `cache-hit-rate`, `cache-hits-count`, `cache-misses-count`, `cache-clearings-count` | CachingCount (all types) |
| | `cache-data-hit-rate`, `cache-html-hit-rate`, `cache-path-hit-rate`, `cache-registry-hit-rate` | CachingCount per type |
| | `cache-size-bytes`, `cache-full-count` (caches at ≥ 95 % of MaxSize) | GetAllCaches() |
| `data-` | `data-items-accessed-count`, `data-physical-reads-count`, `data-physical-writes-count`, `data-client-reads-count` | DataCount |
| `rendering-` | `rendering-requests-count`, `rendering-request-ms`, `rendering-renderings-count`, `rendering-cache-hit-rate`, `rendering-slowest-ms` (slowest per-rendering average this tick) | `Statistics` (request timing, and per-rendering data fed by WebForms and the MVC `renderRendering` pipeline). Not `PresentationCount`, which only WebForms increments, so it reads 0 on MVC |
| `pipeline-` | `pipeline-executed-count`, `pipeline-aborted-count`, `pipeline-processors-count` | JobsCount |
| `jobs-` | `jobs-executed-count`, `jobs-running-count`, `jobs-queued-count` | JobsCount and JobManager (reflection) |
| `publishing-` | `publishing-duration-ms`, `publishing-completed-count`, `publishing-failed-count`, `publishing-items-queued-count` | publish:* events and JobsCount |
| `eventqueue-` | `eventqueue-backlog-count`, `eventqueue-lag-ms` | IEventQueue and the EQStamp property |
| `events-` | `events-raised-count` | SystemCount |
| `search-` | `search-query-ms`, `search-query-count`, `search-query-errors-count`, `search-indexing-ms`, `search-rebuild-ms`, `search-indexes-rebuilding-count` | Solr factory decorator (`Reignite.Sitecore.Counters.Solr` package), `indexing:*` events keyed by (index, full rebuild), and IndexCustodian |
| `xconnect-` | `xconnect-request-ms`, `xconnect-request-count`, `xconnect-request-errors-count` | ISendRequestHandler (10.2+, `Reignite.Sitecore.Counters.XConnect` package) |
| `session-` | `session-acquire-ms`, `session-release-ms` | IHttpModule |
| `logging-` | `logging-errors-count`, `logging-warnings-count` | SystemCount |

**`Reignite.Sitecore.Counters.RenderingHost`, 1.0:**

| Area | Counter | Source |
|---|---|---|
| `layout-` | `layout-request-ms`, `layout-request-count`, `layout-request-errors-count` | HandlerRegistry wrap |
| `edge-` | `edge-request-ms`, `edge-request-count`, `edge-throttled-count` (429) | System.Net.Http meter filtered by host |
| `page-` | `page-render-ms` (total minus layout fetch), `page-layout-errors-count` | IStartupFilter |

