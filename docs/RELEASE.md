# Releasing

Plain SemVer. Each of the four packages carries its own `<Version>` in its csproj (the single source of
truth); patch numbers are independent, every package is 1.2.x or higher. Stable releases only.
Packaging metadata (authors, licence, URLs, symbols, SourceLink) is shared in `Directory.Build.props`;
`node scripts/release.mjs check-packaging` fails if a packable project drifts from it.

## One-time setup (before the first release)

1. GitHub repository variable `NUGET_USER` = the nuget.org account that owns the `Reignite.*` packages.
2. GitHub environment `nuget` (no reviewers).
3. On nuget.org, a **trusted publishing** policy naming this repository, the workflow file `publish.yml`
   and the environment `nuget`. Renaming any of the three breaks the token exchange.

## Steps

1. Feature branches merge into `dev`; `dev` promotes to `main`. CI must be green on `main`.
2. Bump `<Version>` in the csproj of each package that changed, and add a CHANGELOG.md entry.
3. Dry run: `gh workflow run publish.yml --ref main -f push=false` — builds, tests, packs and verifies
   all four packages exist, pushes nothing.
4. Publish: `git tag -a vX.Y.Z -m "X.Y.Z" && git push origin vX.Y.Z`. The tag selects the packages whose csproj
   `<Version>` equals it. The workflow refuses a tag that matches none, a commit not on `main`, and a
   version already on nuget.org or lower than the highest published. Pushing the tag IS the gate; it publishes at once.
5. Verify after 5 - 15 minutes: the package pages, licence acceptance, README rendering, and a clean
   install into a Sitecore web project and a rendering host.

## What CI proves and what it cannot

- **Proven on every build:** the counter names and the wire contract; every probe's arithmetic; the
  config patch names real types, methods and properties; and every Sitecore member the .NET Framework
  package calls resolves against the real Sitecore 9.0, 9.3, 10.0 and 10.4 assemblies (Solr / xConnect
  hooks against 10.4).
- **Not yet proven:** behaviour inside a running Sitecore instance (initialize ordering, event
  parameters, the event-queue SQL against a live database). That needs a Sitecore licence and a
  real-host harness, modelled on the Optimizely counters harness.

## Drift

`release-drift.yml` runs weekly (Claude-free, read-only) and compares `main` with nuget.org per package.
It fails when `main` has been ahead longer than `maxAheadDays` or is behind. The threshold is in one
place: `scripts/release-config.json`. Logic and tests: `scripts/release-lib.mjs`, `scripts/release-lib.test.mjs`.
