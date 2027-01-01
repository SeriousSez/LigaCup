import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { runInNewContext } from 'node:vm';

globalThis.window = { location: { hostname: 'localhost' } } as any;
const { modes, themes, preferences } = await import('../src/app/core/appearance');
const html = readFileSync('src/index.html', 'utf8');
const script = html.slice(0, html.indexOf('</head>')).match(/<script>([\s\S]*?)<\/script>/)![1];

function firstFrame(guest: string, session?: string) {
  const dataset = {};
  runInNewContext(script, {
    document: { documentElement: { dataset } },
    localStorage: { getItem: (key: string) => key === 'ligacup.auth' ? session : guest }
  });
  return dataset;
}

test('pre-paint and app accept the same modes and palettes, including a signed-in override', () => {
  for (const mode of modes) for (const theme of Object.keys(themes)) {
    const value = { mode, theme };
    const guest = JSON.stringify(value);
    assert.deepEqual(firstFrame(guest), preferences(JSON.parse(guest)));
    assert.deepEqual(firstFrame('{"theme":"crimson"}', JSON.stringify({ refreshToken: 'test', appearance: value })), value);
  }
});

test('damaged storage, unknown choices and older sessions safely fall back to defaults', () => {
  assert.deepEqual(firstFrame('{', 'bad'), preferences());
  assert.deepEqual(firstFrame('{"mode":"dark","theme":"constructor"}'), { mode: 'dark', theme: 'classic' });
  assert.deepEqual(firstFrame('{"mode":"other","theme":"stadium"}'), { mode: 'system', theme: 'stadium' });
  assert.deepEqual(firstFrame('{"mode":"dark","theme":"midnight"}', '{"refreshToken":"legacy"}'), preferences());
});
