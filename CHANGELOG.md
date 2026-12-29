# Changelog

All four packages follow plain [SemVer](https://semver.org). The version of record is the
`<Version>` in each package's csproj; patch numbers are independent per package. Release tags are
`v<semver>`.

## 1.2.0

- All four packages (`Reignite.Sitecore.Counters`, `.Solr`, `.XConnect`, `.RenderingHost`) move to 1.2.0.
- Versioning: each csproj owns its `<Version>`; the shared one in `Directory.Build.props` is gone.
- Packaging: symbol packages (`.snupkg`), SourceLink, deterministic CI builds, shared default tags.
- Release safety: the publish workflow fails unless the tag equals the csproj version of the packages
  it publishes, the commit is on `main`, and the version is neither already on nuget.org nor lower than
  the highest published. A weekly workflow flags a `main` version that has sat unpublished too long.
- No change to counters, behaviour or licence terms.

## 1.0.0

- Initial release.
