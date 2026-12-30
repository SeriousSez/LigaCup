// Run from ligacup-web. Keep the approved registry inputs separate from advisory policy.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { existsSync, readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { resolve } from 'node:path';

function reviewed(file, digest) {
  const text = readFileSync(file, 'utf8').replaceAll('\r\n', '\n');
  assert.equal(createHash('sha256').update(text).digest('hex'), digest,
    `Review ${file}, including all transitive prerelease versions and paths, before updating its digest`);
  return JSON.parse(text);
}

assert.equal(process.version, 'v24.24.0');
const manifest = reviewed('package.json', 'dc72dbfa331b9752a1961c42d77972ee27d8724f783cffa8e78cd51ff61903c3');
assert.equal(manifest.packageManager, 'npm@11.21.3');
const { packages } = reviewed('package-lock.json', '5cf98ab79bb15fae0d5da93c868bb382c1a74fc5f8f6e138091392427f00104c');
const installed = process.argv[2] === 'installed';
assert.ok(installed || process.argv[2] === 'inputs');
let count = 0;
for (const [path, entry] of Object.entries(packages)) {
  if (!path) continue;
  assert.equal(new URL(entry.resolved).origin, 'https://registry.npmjs.org', path);
  assert.match(entry.integrity, /^sha512-[A-Za-z0-9+/]{86}==$/, path);
  assert.doesNotMatch(path, /node_modules\/(tar|pacote|node-gyp)$/, path);
  if (!installed) continue;
  const file = path + '/package.json';
  if (!existsSync(file) && entry.optional) continue;
  assert.equal(JSON.parse(readFileSync(file, 'utf8')).version, entry.version, path);
  count++;
}

if (installed) {
  // The supported x64 builds must work with prebuilt binaries and all install hooks disabled.
  const require = createRequire(resolve('package.json'));
  for (const name of ['@parcel/watcher', 'lmdb', 'msgpackr-extract', 'rolldown', 'oxc-parser']) require(name);
  require('esbuild').transformSync('const x: number = 1', { loader: 'ts' });
  console.log(`Matched ${count} installed lock locations and loaded native dependencies`);
}
