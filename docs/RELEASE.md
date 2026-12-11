# Releasing

Both packages share one `<Version>` in `Directory.Build.props` and are published together.
Versions are stable releases only (no `-preview` suffixes).

## One-time setup (before the first release)

1. GitHub repository variable `NUGET_USER` = the nuget.org account that owns the `Reignite.*` packages.
2. GitHub environment `nuget` (no reviewers).
3. On nuget.org, a **trusted publishing** policy naming this repository, the workflow file `publish.yml`
   and the environment `nuget`. Renaming any of the three breaks the token exchange.

## Steps

1. Feature branches merge into `dev`; `dev` promotes to `main`. CI must be green on `main`.
2. Bump `<Version>` in `Directory.Build.props` (nuget.org refuses a version it already has).
3. Dry run: `gh workflow run publish.yml --ref main -f push=false` — builds, tests, packs and verifies
   both packages exist, pushes nothing.
4. Publish: `git tag -a vX.Y.Z -m "X.Y.Z" && git push origin vX.Y.Z`. The workflow refuses a tag that
   does not match `<Version>` or is not on `main`. Pushing the tag IS the gate; it publishes at once.
5. Verify after 5 - 15 minutes: both package pages, licence acceptance, README rendering, and a clean
   install into a Sitecore web project and a rendering host.

## What CI proves and what it cannot

- **Proven on every build:** the counter names and the wire contract; every probe's arithmetic; the
  config patch names real types, methods and properties; and every Sitecore member the .NET Framework
  package calls resolves against the real Sitecore 9.0, 9.3, 10.0 and 10.4 assemblies (Solr / xConnect
  hooks against 10.4).
- **Not yet proven:** behaviour inside a running Sitecore instance (initialize ordering, event
  parameters, the event-queue SQL against a live database). That needs a Sitecore licence and a
  real-host harness, modelled on the Optimizely counters harness.
