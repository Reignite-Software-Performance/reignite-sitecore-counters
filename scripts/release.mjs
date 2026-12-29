#!/usr/bin/env node
// CLI over release-lib.mjs. Never publishes anything; read-only against nuget.org and git.
//   node scripts/release.mjs check-packaging
//   node scripts/release.mjs publish-plan [--tag vX.Y.Z]   (selects packages, runs the drift check)
//   node scripts/release.mjs weekly
// publish-plan writes `ids=<space separated PackageIds>` to $GITHUB_OUTPUT when set.
import { readFileSync, appendFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import * as L from './release-lib.mjs';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const cfg = L.loadConfig(root);
const [cmd, ...rest] = process.argv.slice(2);
const argOf = (n) => { const i = rest.indexOf(n); return i >= 0 ? rest[i + 1] : ''; };
const fail = (msgs) => { for (const m of msgs) console.log(`::error::${m}`); process.exit(1); };

async function fetchPublished(packages) {
  const out = {};
  for (const p of packages) {
    const id = p.id.toLowerCase();
    const res = await fetch(`${cfg.nugetFlatContainer}/${id}/index.json`);
    if (res.status === 404) { out[id] = []; continue; }
    if (!res.ok) throw new Error(`nuget.org ${id}: HTTP ${res.status}`);
    out[id] = (await res.json()).versions ?? [];
  }
  return out;
}

const packages = L.readPackages(root);

if (cmd === 'check-packaging') {
  const read = (f, enc) => { try { return readFileSync(join(root, f), enc); } catch { return null; } };
  const props = readFileSync(join(root, 'Directory.Build.props'), 'utf8');
  const errs = [
    ...L.checkPackaging(props, packages, cfg.minimumVersion),
    ...L.checkCopyrightYears(Object.fromEntries(L.YEAR_CHECKED_FILES.map((f) => [f, read(f, 'utf8')]))),
    ...L.checkPackageIcon(props, read('packaging/icon.png')),
  ];
  if (errs.length) fail(errs);
  console.log(`packaging ok: ${packages.map((p) => `${p.id}@${p.version}`).join(', ')}`);
} else if (cmd === 'publish-plan') {
  const { selected, errors } = L.selectForPublish(packages, argOf('--tag'));
  if (errors.length) fail(errors);
  const drift = L.checkDrift(selected, await fetchPublished(selected));
  if (drift.length) fail(drift);
  console.log(`publishing: ${selected.map((p) => `${p.id}@${p.version}`).join(', ')}`);
  if (process.env.GITHUB_OUTPUT) appendFileSync(process.env.GITHUB_OUTPUT, `ids=${selected.map((p) => p.id).join(' ')}\n`);
} else if (cmd === 'weekly') {
  // A shallow clone makes `git log -S` name the shallow boundary as the commit that introduced the
  // version, so every version would look brand new and the check would pass for the wrong reason.
  if (execFileSync('git', ['rev-parse', '--is-shallow-repository'], { cwd: root, encoding: 'utf8' }).trim() === 'true') {
    fail(['shallow clone: cannot tell when the version landed. Check out with fetch-depth: 0.']);
  }
  const aheadSince = (p) => {
    const iso = execFileSync('git', ['log', '-1', '--format=%cI', `-S<Version>${p.version}</Version>`, '--', p.path],
      { cwd: root, encoding: 'utf8' }).trim();
    // No fallback to "now": that would report a version of unknown age as brand new.
    if (!iso) fail([`${p.id}: no commit on this branch introduced <Version>${p.version}</Version> in ${p.path}`]);
    return iso;
  };
  const rows = L.evaluateWeekly(packages, await fetchPublished(packages), { maxAheadDays: cfg.maxAheadDays, now: new Date(), aheadSince });
  let bad = false;
  for (const r of rows) {
    const level = r.level === 'ok' ? 'notice' : r.level;
    console.log(`::${level}::${r.message}`);
    if (r.level === 'error') bad = true;
  }
  process.exit(bad ? 1 : 0);
} else {
  console.error('usage: release.mjs check-packaging | publish-plan [--tag vX.Y.Z] | weekly');
  process.exit(2);
}
