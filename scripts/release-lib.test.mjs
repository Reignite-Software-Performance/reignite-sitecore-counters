import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';
import * as L from './release-lib.mjs';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const pk = (id, version) => ({ id, version, path: `src/${id}/${id}.csproj`, description: 'd', overrides: [] });

test('compareSemver orders numerically and by prerelease', () => {
  assert.equal(L.compareSemver('1.2.0', '1.10.0'), -1);
  assert.equal(L.compareSemver('1.2.0', '1.2.0'), 0);
  assert.equal(L.compareSemver('1.2.0-rc.1', '1.2.0'), -1);
  assert.equal(L.compareSemver('1.2.0-rc.2', '1.2.0-rc.10'), -1);
  assert.equal(L.compareSemver('2.0.0', '1.99.99'), 1);
  assert.throws(() => L.parseSemver('1.2'));
});

test('selectForPublish: tag selects only packages whose version equals the tag', () => {
  const pkgs = [pk('A', '1.2.0'), pk('B', '1.2.1')];
  assert.deepEqual(L.selectForPublish(pkgs, 'v1.2.1').selected.map((p) => p.id), ['B']);
  assert.equal(L.selectForPublish(pkgs, 'v1.3.0').errors.length, 1);
  assert.equal(L.selectForPublish(pkgs, '1.2.0').errors.length, 1);
  assert.equal(L.selectForPublish(pkgs, 'vbad').errors.length, 1);
  assert.equal(L.selectForPublish(pkgs, '').selected.length, 2);
});

test('checkDrift fails on existing or lower versions, passes on higher or first publish', () => {
  const a = pk('Reignite.X', '1.2.0');
  assert.equal(L.checkDrift([a], {}).length, 0);
  assert.equal(L.checkDrift([a], { 'reignite.x': ['1.0.0'] }).length, 0);
  assert.match(L.checkDrift([a], { 'reignite.x': ['1.0.0', '1.2.0'] })[0], /already exists/);
  assert.match(L.checkDrift([a], { 'reignite.x': ['1.3.0'] })[0], /lower than/);
});

test('evaluateWeekly: ok, notice within limit, error past limit, error when behind', () => {
  const now = new Date('2026-12-28T00:00:00Z');
  const opts = (since) => ({ maxAheadDays: 7, now, aheadSince: () => since });
  const pub = { 'reignite.x': ['1.2.0'] };
  assert.equal(L.evaluateWeekly([pk('Reignite.X', '1.2.0')], pub, opts('2026-01-01'))[0].level, 'ok');
  assert.equal(L.evaluateWeekly([pk('Reignite.X', '1.2.1')], pub, opts('2026-12-25'))[0].level, 'notice');
  assert.equal(L.evaluateWeekly([pk('Reignite.X', '1.2.1')], pub, opts('2026-12-20'))[0].level, 'error');
  assert.equal(L.evaluateWeekly([pk('Reignite.X', '1.1.0')], pub, opts('2026-12-20'))[0].level, 'error');
  assert.equal(L.evaluateWeekly([pk('Reignite.X', '1.2.0')], {}, opts('2026-12-20'))[0].level, 'error');
});

test('checkPackaging flags a missing shared prop, a Version in props, an override and a low version', () => {
  const props = readFileSync(join(root, 'Directory.Build.props'), 'utf8');
  assert.deepEqual(L.checkPackaging(props, [pk('A', '1.2.0')], '1.2.0'), []);
  assert.ok(L.checkPackaging(props.replace('<Authors>', '<X>'), [pk('A', '1.2.0')], '1.2.0').length);
  assert.ok(L.checkPackaging(props + '<Version>1.0.0</Version>', [pk('A', '1.2.0')], '1.2.0').length);
  assert.ok(L.checkPackaging(props, [{ ...pk('A', '1.2.0'), overrides: ['Authors'] }], '1.2.0').length);
  assert.ok(L.checkPackaging(props, [pk('A', '1.0.0')], '1.2.0').length);
});

test('the real repository passes the packaging check and carries four packages at >= 1.2.0', () => {
  const pkgs = L.readPackages(root);
  assert.equal(pkgs.length, 4);
  const props = readFileSync(join(root, 'Directory.Build.props'), 'utf8');
  assert.deepEqual(L.checkPackaging(props, pkgs, L.loadConfig(root).minimumVersion), []);
});
