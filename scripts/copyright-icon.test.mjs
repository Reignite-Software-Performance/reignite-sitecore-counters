import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { checkCopyrightYears, checkPackageIcon, YEAR_CHECKED_FILES } from './release-lib.mjs';

test('copyright years: only 2019-2027 passes; upstream attribution is ignored', () => {
  const ok = Object.fromEntries(YEAR_CHECKED_FILES.map((f) => [f, 'Copyright (c) 2019-2027 Reignite\nCopyright 2010-2020 Upstream Holder']));
  assert.deepEqual(checkCopyrightYears(ok), []);
  for (const bad of ['Copyright (c) 2019-2026 Reignite', 'Copyright (c) 2025-2027 Reignite', 'Copyright (c) Reignite', 'Copyright (c) 2024-2027 Reignite', 'Copyright (c) 2019-2027, 2028-2029 Reignite']) {
    assert.ok(checkCopyrightYears({ ...ok, LICENSE: bad }).length, bad);
  }
  assert.ok(checkCopyrightYears({ ...ok, NOTICE: null }).some((e) => /NOTICE: missing/.test(e)));
});

test('the real LICENSE/NOTICE/README/props carry 2019-2027 and the real icon is wired', async () => {
  const root = path.resolve(import.meta.dirname, '..');
  const files = Object.fromEntries(await Promise.all(YEAR_CHECKED_FILES.map(async (f) => [f, await readFile(path.join(root, f), 'utf8')])));
  assert.deepEqual(checkCopyrightYears(files), []);
  assert.deepEqual(checkPackageIcon(files['Directory.Build.props'], await readFile(path.join(root, 'packaging', 'icon.png'))), []);
});

test('package icon check flags a missing prop, unpacked icon, missing or non-square file', () => {
  const png = Buffer.alloc(24); png.writeUInt32BE(0x89504e47, 0); png.writeUInt32BE(256, 16); png.writeUInt32BE(256, 20);
  const props = '<Project><PackageIcon>icon.png</PackageIcon><None Include="$(MSBuildThisFileDirectory)packaging/icon.png" Pack="true" PackagePath="\\" /></Project>';
  assert.deepEqual(checkPackageIcon(props, png), []);
  assert.ok(checkPackageIcon(props.replace('<PackageIcon>icon.png</PackageIcon>', ''), png).length);
  assert.ok(checkPackageIcon(props.replace('Pack="true"', ''), png).length);
  assert.ok(checkPackageIcon(props, null).length);
  png.writeUInt32BE(100, 20);
  assert.ok(checkPackageIcon(props, png).length);
});
