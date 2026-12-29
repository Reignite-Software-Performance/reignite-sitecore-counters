// Pure, testable release logic: SemVer parsing, csproj discovery, publish and drift decisions,
// and the packaging-metadata check. No network or git here; callers inject those.
import { readFileSync, readdirSync, existsSync } from 'node:fs';
import { join } from 'node:path';

const SEMVER = /^(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?$/;

export function parseSemver(text) {
  const m = SEMVER.exec(String(text).trim());
  if (!m) throw new Error(`not a SemVer version: "${text}"`);
  return { major: +m[1], minor: +m[2], patch: +m[3], pre: m[4] ? m[4].split('.') : [] };
}

function cmpIdent(a, b) {
  const an = /^\d+$/.test(a), bn = /^\d+$/.test(b);
  if (an && bn) return Math.sign(+a - +b);
  if (an) return -1;
  if (bn) return 1;
  return a < b ? -1 : a > b ? 1 : 0;
}

export function compareSemver(a, b) {
  const x = parseSemver(a), y = parseSemver(b);
  for (const k of ['major', 'minor', 'patch']) if (x[k] !== y[k]) return Math.sign(x[k] - y[k]);
  if (!x.pre.length && !y.pre.length) return 0;
  if (!x.pre.length) return 1;
  if (!y.pre.length) return -1;
  for (let i = 0; i < Math.max(x.pre.length, y.pre.length); i++) {
    if (x.pre[i] === undefined) return -1;
    if (y.pre[i] === undefined) return 1;
    const c = cmpIdent(x.pre[i], y.pre[i]);
    if (c) return c;
  }
  return 0;
}

export function highest(versions) {
  return versions.length ? versions.reduce((a, b) => (compareSemver(a, b) >= 0 ? a : b)) : null;
}

const tag = (xml, name) => {
  const m = new RegExp(`<${name}>([^<]*)</${name}>`).exec(xml);
  return m ? m[1].trim() : null;
};

export function parseCsproj(xml, path = '') {
  return {
    path,
    packable: /<IsPackable>\s*true\s*<\/IsPackable>/i.test(xml),
    id: tag(xml, 'PackageId'),
    version: tag(xml, 'Version'),
    description: tag(xml, 'Description'),
    tags: tag(xml, 'PackageTags'),
    overrides: ['Authors', 'Company', 'Copyright', 'PackageLicenseFile', 'PackageLicenseExpression',
      'RepositoryUrl', 'PackageProjectUrl', 'PackageReadmeFile'].filter((n) => tag(xml, n) !== null),
  };
}

export function readPackages(root) {
  const src = join(root, 'src');
  const out = [];
  for (const d of readdirSync(src, { withFileTypes: true })) {
    if (!d.isDirectory()) continue;
    const dir = join(src, d.name);
    for (const f of readdirSync(dir)) {
      if (!f.endsWith('.csproj')) continue;
      const p = parseCsproj(readFileSync(join(dir, f), 'utf8'), join('src', d.name, f).replaceAll('\\', '/'));
      if (p.packable) out.push(p);
    }
  }
  return out;
}

// Which packages a publish run covers. A tag v<semver> selects the packages whose csproj version
// equals the tag; a dispatch (no tag) covers all. Errors when a tag matches none.
export function selectForPublish(packages, tagName) {
  if (!tagName) return { selected: packages, errors: [] };
  const m = /^v(.+)$/.exec(tagName);
  if (!m) return { selected: [], errors: [`tag "${tagName}" is not of the form v<semver>`] };
  try { parseSemver(m[1]); } catch (e) { return { selected: [], errors: [e.message] }; }
  const selected = packages.filter((p) => p.version === m[1]);
  const errors = selected.length ? [] : [
    `tag ${tagName} matches no package csproj version (${packages.map((p) => `${p.id}=${p.version}`).join(', ')})`];
  return { selected, errors };
}

// published: { [lowercase id]: string[] versions on nuget.org }
export function checkDrift(selected, published) {
  const errors = [];
  for (const p of selected) {
    const known = published[p.id.toLowerCase()] ?? [];
    if (known.some((v) => compareSemver(v, p.version) === 0)) {
      errors.push(`${p.id} ${p.version} already exists on nuget.org`);
      continue;
    }
    const top = highest(known);
    if (top && compareSemver(p.version, top) < 0) {
      errors.push(`${p.id} ${p.version} is lower than the highest published version ${top}`);
    }
  }
  return errors;
}

// Weekly comparison. aheadSince(pkg) returns the ISO date main first carried the current version.
export function evaluateWeekly(packages, published, { maxAheadDays, now, aheadSince }) {
  return packages.map((p) => {
    const top = highest(published[p.id.toLowerCase()] ?? []);
    if (!top) return { id: p.id, main: p.version, latest: null, level: 'error', message: `${p.id} has no published version on nuget.org` };
    const c = compareSemver(p.version, top);
    if (c === 0) return { id: p.id, main: p.version, latest: top, level: 'ok', message: `${p.id} ${p.version} is published` };
    if (c < 0) return { id: p.id, main: p.version, latest: top, level: 'error', message: `${p.id} main ${p.version} is BEHIND nuget.org ${top}` };
    const days = (now - new Date(aheadSince(p))) / 86400000;
    const stale = days > maxAheadDays;
    return {
      id: p.id, main: p.version, latest: top, level: stale ? 'error' : 'notice', days,
      message: `${p.id} main ${p.version} is ahead of nuget.org ${top} for ${days.toFixed(1)} days (limit ${maxAheadDays})`,
    };
  });
}

const REQUIRED_PROPS = ['Authors', 'Company', 'Copyright', 'PackageLicenseFile', 'PackageProjectUrl',
  'RepositoryUrl', 'PackageReadmeFile', 'PackageIcon', 'PackageTags', 'IncludeSymbols', 'SymbolPackageFormat',
  'PublishRepositoryUrl', 'Deterministic', 'ContinuousIntegrationBuild'];

export function checkPackaging(rawPropsXml, packages, minimumVersion) {
  const propsXml = rawPropsXml.replace(/<!--[\s\S]*?-->/g, "");
  const errors = [];
  for (const n of REQUIRED_PROPS) {
    if (!new RegExp(`<${n}[ >]`).test(propsXml)) errors.push(`Directory.Build.props is missing <${n}>`);
  }
  if (/<Version>/.test(propsXml)) errors.push('Directory.Build.props must not define <Version>; each csproj owns its own');
  if (!packages.length) errors.push('no packable projects found');
  for (const p of packages) {
    if (!p.id) errors.push(`${p.path}: missing <PackageId>`);
    if (!p.description) errors.push(`${p.path}: missing <Description>`);
    if (!p.version) errors.push(`${p.path}: missing <Version>`);
    else {
      try {
        if (compareSemver(p.version, minimumVersion) < 0) errors.push(`${p.path}: version ${p.version} is below ${minimumVersion}`);
      } catch (e) { errors.push(`${p.path}: ${e.message}`); }
    }
    for (const o of p.overrides) errors.push(`${p.path}: overrides shared <${o}>; set it only in Directory.Build.props`);
  }
  return errors;
}

export function loadConfig(root) {
  return JSON.parse(readFileSync(join(root, 'scripts', 'release-config.json'), 'utf8'));
}

export function hasProps(root) { return existsSync(join(root, 'Directory.Build.props')); }

/** Licence/copyright year range every Reignite copyright line must carry (Jeff 2026-12-28). */
export const COPYRIGHT_YEARS = '2019-2027';
export const YEAR_CHECKED_FILES = ['LICENSE', 'NOTICE', 'README.md', 'Directory.Build.props'];

/** files: { name: text|null }. Every "Copyright (c) ... Reignite" line must carry exactly COPYRIGHT_YEARS; upstream (Apache) attribution lines never mention Reignite and are not touched. */
export function checkCopyrightYears(files) {
  const errors = [];
  for (const name of YEAR_CHECKED_FILES) {
    const text = files[name];
    if (text == null) { errors.push(`${name}: missing`); continue; }
    const lines = text.split(/\r?\n/).filter((l) => /Copyright \(c\)/i.test(l) && /Reignite/.test(l));
    if (!lines.length) errors.push(`${name}: no "Copyright (c) ${COPYRIGHT_YEARS} Reignite ..." line`);
    for (const l of lines) {
      const ranges = l.match(/\b(?:19|20)\d{2}\s*[-\u2013]\s*(?:19|20)\d{2}\b/g) ?? [];
      if (ranges.length !== 1 || ranges[0] !== COPYRIGHT_YEARS) errors.push(`${name}: copyright year range must be ${COPYRIGHT_YEARS}: ${l.trim()}`);
    }
  }
  return errors;
}

/** Package icon: PackageIcon=icon.png in the shared props, packed at the nupkg root, a square PNG on disk. */
export function checkPackageIcon(propsXml, iconBytes) {
  const errors = [];
  const xml = propsXml.replace(/<!--[\s\S]*?-->/g, '');
  if (!/<PackageIcon>\s*icon\.png\s*<\/PackageIcon>/.test(xml)) errors.push('Directory.Build.props: <PackageIcon>icon.png</PackageIcon> is required');
  if (!/<None\s+Include="[^"]*packaging[\\/]icon\.png"[^>]*Pack="true"[^>]*PackagePath="\\"/.test(xml)) errors.push('Directory.Build.props: packaging/icon.png must be packed at the package root (PackagePath="\\")');
  if (!iconBytes) errors.push('packaging/icon.png is missing');
  else if (iconBytes.length < 24 || iconBytes.readUInt32BE(0) !== 0x89504e47) errors.push('packaging/icon.png is not a PNG');
  else {
    const w = iconBytes.readUInt32BE(16), h = iconBytes.readUInt32BE(20);
    if (w !== h || w < 128 || w > 1024) errors.push(`packaging/icon.png must be square, 128-1024 px (is ${w}x${h})`);
  }
  return errors;
}
