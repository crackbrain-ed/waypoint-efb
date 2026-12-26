import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { followTheme, setTheme, themeChoice } from './theme.ts';

const world = globalThis as unknown as { window?: unknown; __TABLET__: boolean };
world.__TABLET__ = false;
afterEach(() => { delete world.window; world.__TABLET__ = false; });

const page = () => {
  const set: Record<string, string> = {};
  return { set, root: { setAttribute: (name: string, value: string) => { set[name] = value; } } as unknown as HTMLElement };
};
/** A Windows set to light or dark, that can change. */
const windows = (light: boolean) => {
  const heard = new Set<() => void>(), asked: string[] = [];
  const list = { matches: light, addEventListener: (_: string, f: () => void) => heard.add(f), removeEventListener: (_: string, f: () => void) => heard.delete(f) };
  world.window = { matchMedia: (query: string) => { asked.push(query); return list; } };
  return { asked, heard, turn: (now: boolean) => { list.matches = now; for (const f of heard) f(); } };
};

test('only dark, light and windows are a choice', () => {
  for (const kept of ['dark', 'light', 'windows']) assert.equal(themeChoice(kept), kept);
  for (const kept of [null, undefined, '', 'Dark', 'light ', 'sepia', '"><script>', 'dark"] *', 1, true, {}, ['dark'], { toString: () => 'light' }]) assert.equal(themeChoice(kept), null);
});

test('the kept theme wins over Windows, and does not follow it', () => {
  const pc = windows(true), { set, root } = page();
  setTheme(root, 'dark');
  assert.deepEqual(set, { 'data-wl-theme': 'dark' });
  assert.equal(pc.heard.size, 0);
  setTheme(root, 'light');
  assert.equal(set['data-wl-theme'], 'light');
});

test('as Windows: the theme of the PC, also when it changes, until it is stopped', () => {
  const pc = windows(true), { set, root } = page();
  const stop = setTheme(root, 'windows');
  assert.deepEqual(pc.asked, ['(prefers-color-scheme: light)']);
  assert.equal(set['data-wl-theme'], 'light');
  pc.turn(false);
  assert.equal(set['data-wl-theme'], 'dark');
  stop();
  pc.turn(true);
  assert.equal(set['data-wl-theme'], 'dark');
});

test('a value nobody offers is ignored: the page follows Windows and the value is not drawn anywhere', () => {
  windows(true);
  const { set, root } = page();
  setTheme(root, 'light"><script>');
  assert.deepEqual(set, { 'data-wl-theme': 'light' });
});

test('Dark where nothing is kept and the browser can\'t say', () => {
  const says = () => { const { set, root } = page(); setTheme(root, null)(); return set['data-wl-theme']; };
  assert.equal(says(), 'dark', 'no window');
  world.window = {};
  assert.equal(says(), 'dark', 'no matchMedia');
  world.window = { matchMedia: () => { throw new Error('no'); } };
  assert.equal(says(), 'dark', 'matchMedia fails');
  // An older browser: an answer without a way to listen.
  world.window = { matchMedia: () => ({ matches: false }) };
  assert.equal(says(), 'dark');
});

test('still mode is set in the tablet\'s version, whatever the theme, and never on the PC', () => {
  world.__TABLET__ = true;
  for (const kept of ['light', null]) {
    const { set, root } = page();
    setTheme(root, kept);
    assert.equal(set['data-wl-motion'], 'still');
  }
  world.__TABLET__ = false;
  const { set, root } = page();
  setTheme(root, 'light');
  assert.equal('data-wl-motion' in set, false);
});

test('another choice is on at once, and the one before it no longer follows Windows', () => {
  const pc = windows(true), { set, root } = page(), told = new Set<() => void>();
  let kept: string | null = null;
  const stop = followTheme(root, () => kept, (tell) => { told.add(tell); return () => told.delete(tell); }), choose = (to: string | null) => { kept = to; told.forEach((t) => t()); };
  assert.equal(set['data-wl-theme'], 'light');
  choose('dark');
  assert.deepEqual([set['data-wl-theme'], pc.heard.size], ['dark', 0]);
  choose('windows');
  assert.deepEqual([set['data-wl-theme'], pc.heard.size], ['light', 1]);
  stop();
  assert.deepEqual([told.size, pc.heard.size], [0, 0]);
});
