// R6, the rule of the tablet's version: every route that opens a window on the PC waits for the page's question, and nothing goes out behind it.
// And its wallpapers come out of files. The other rules that are kept are in kept.test.ts.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, afterEach, test } from 'node:test';
import type { Snapshot } from '../state.ts';
import { WINDOW_ROUTES } from '../onThePc.ts';

process.env.WAYPOINT_PAGE = 'tablet';
const line = await import('../testing/line.ts'), { load } = await import('../testing/snapshots.ts'), { act, close, document, source, window } = await import('../testing/dom.ts'), { lit, sceneMade } = await import('../testing/look.ts');
// The page's own module: what is imported by its path is another copy.
const { post } = await source('/src/answer.ts') as typeof import('../answer.ts');
const { tick, until } = line, ends: (() => void)[] = [];
after(close);
afterEach(() => { ends.splice(0).forEach((end) => end()); });

const SAYS = "This opens on your PC's screen. It can cover the sim.";
const question = () => [...document.querySelectorAll<HTMLElement>('.wl-dialog')].find((d) => d.querySelector('[data-press="pc.open"]')) ?? null;
const answer = async (id: 'pc.open' | 'pc.notNow') => { act(() => question()!.querySelector<HTMLElement>(`[data-press="${id}"]`)!.click()); await tick(); };
const open = async (more: object = {}, told = load('start-empty'), gets: Record<string, () => unknown> = {}) => { const all = await line.openLine(told, { lock: { here: 'device', ...more }, gets }); ends.push(all.end); return all; };
/** Sends it as the page does, and holds what became of it. */
const goes = async (url: string, body?: unknown) => { const out: { code?: string; message?: string } = {}; act(() => void post(url, body).catch((e) => Object.assign(out, { code: e.code, message: e.message }))); await tick(); return out; };

test('risk R6: every route that opens a window waits for the question, and Not now sends nothing', async () => {
  const { sent } = await open();
  for (const route of WINDOW_ROUTES) {
    const url = route.replace(/\{[^}]+\}/g, 'x1'), body = route === '/api/reset' ? { kind: 'settings', word: '', copy: true } : route.startsWith('/api/plugins/') ? { key: 'open' } : { a: 1 }, n = sent.length;
    const told = await goes(url, body);
    assert.ok(question()?.textContent!.includes(SAYS), route);
    assert.equal(sent.length, n, `${route}: nothing went out before the answer`);
    await answer('pc.notNow');
    assert.deepEqual([sent.length, question(), told.code, told.message], [n, null, 'not-now', ''], route);
    await goes(url, body);
    assert.equal(sent.length, n, route);
    await answer('pc.open');
    assert.deepEqual(sent.slice(n).map((s) => [s.url, s.body]), [[url, body]], route);
  }
});

test('R6: a press that opens nothing is not asked about', async () => {
  const { sent } = await open();
  for (const [url, body] of [['/api/flights', { scenario: 'justFly' }], ['/api/flights', { scenario: 'simbriefVatsim', planId: '1' }], ['/api/airline/jumpseat', { icao: 'XEXA', notThrough: true }],
    ['/api/reset', { kind: 'settings', word: '', copy: false }], ['/api/flights/x1/cancel', undefined], ['/api/flights/x1/plan/read', { reason: 'made' }], ['/api/airline/read', { again: true }],
    ['/api/plugins/x1/settings', { key: 'use', version: 'A1', value: true }]] as const) {
    const n = sent.length;
    await goes(url, body);
    assert.equal(question(), null, url);
    assert.equal(sent.length, n + 1, url);
  }
});

test('risk R6: one place alone asks the core, so nothing goes past the question', () => {
  const folder = new URL('../', import.meta.url), files = readdirSync(folder, { recursive: true }).map(String).filter((f) => /\.tsx?$/.test(f) && !/\.test\.ts$|testing/.test(f));
  assert.ok(files.length > 100);
  // In answer.ts: `request`, and the pictures, which are only read.
  assert.deepEqual(files.flatMap((f) => [...readFileSync(new URL(f.replaceAll('\\', '/'), folder), 'utf8').matchAll(/(?<!this\.)\bfetch\(|XMLHttpRequest|sendBeacon/g)].map(() => f)), ['answer.ts', 'answer.ts']);
});

test('risk R6: locked, or as the page locks, nothing goes out', async () => {
  const { page, sent } = await open({ pinSet: true }), pin = { locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'device' as const };
  const told = await goes('/api/backup/folder');
  assert.ok(question());
  page.update(null, false, pin);
  await tick();
  assert.deepEqual([sent, told.code, question()], [[], 'not-now', null]);
  await assert.rejects(post('/api/backup/folder'), { code: 'not-now' });
  assert.deepEqual(sent, []);
});

test("risk 1: the tablet draws the PC's picture from the file of each scene, and where no file comes the plain ground", async () => {
  const { compose, shippedWallpapers } = await source('/src/wallpapers.ts') as typeof import('../wallpapers.ts'), { drawingText, sceneText, slots, types } = await source('/src/wallpaperArt.ts') as typeof import('../wallpaperArt.ts');
  const { place, resolve, sceneDataUrl } = await source('/src/wallpaperAircraft.ts') as typeof import('../wallpaperAircraft.ts'), folder = new URL('../../../../design-system/wallpapers/', import.meta.url), asked: string[] = [];
  const shown = { ...load('vatsim-cruise'), wallpaper: { id: 'dusk-city', own: false, strength: 45, tint: 'theme', showAircraft: true } } as Snapshot, src = shippedWallpapers[0].src;
  let come = (_: Response) => {};
  lit({ 'dusk-city': [[4, 4, 4]] });
  const gets = { [src]: () => { asked.push(src); return new Promise<Response>((ok) => { come = ok; }); } };
  const bare = await open({}, { ...shown, wallpaper: { ...shown.wallpaper!, showAircraft: false } }, gets), seen = () => bare.page.find<HTMLElement>('.wl-sky-ground').style.getPropertyValue('--wl-sky-ground-veil');
  for (let i = 0; i < 20; i++) await tick();
  const alone = seen();
  act(() => bare.page.update(shown));
  for (let i = 0; i < 20; i++) await tick();
  assert.deepEqual([seen(), asked.splice(0)], [alone, [src]], 'an aircraft that comes later changes nothing before it is there');
  come(new Response('', { status: 404 }));
  await tick();
  ends.splice(0).forEach((end) => end());
  const { page } = await open({}, shown, gets);
  const picture = () => page.all('.wl-sky-ground__picture'), veil = () => page.find<HTMLElement>('.wl-sky-ground').style.getPropertyValue('--wl-sky-ground-veil'), first = veil();
  for (let i = 0; i < 20; i++) await tick();
  assert.equal(veil(), first, 'while the file is on its way how much shows stays');
  come(new Response('', { status: 404 }));
  for (let i = 0; i < 20; i++) await tick();
  assert.ok(Number(alone) < Number(first) && veil() === alone, 'the scene alone, with its own light');
  assert.deepEqual([picture().map((i) => i.getAttribute('src')), asked], [[src], [src]]);
  act(() => { picture()[0].dispatchEvent(new window.Event('error')); });
  assert.deepEqual([picture().length, page.all('.wl-sky-ground__sky').length], [0, 1]);
  const fileOf = (url: string) => new Response(readFileSync(new URL(`${shippedWallpapers.find((w) => w.src === url)!.id}.svg`, folder)));
  // Another wallpaper is picked while the first file still loads, and the first comes last.
  ends.splice(0).forEach((end) => end());
  const other = shippedWallpapers.find((w) => w.id === 'summer-coast')!.src, waiting = new Map<string, () => void>();
  const two = await open({}, shown, Object.fromEntries([src, other].map((url) => [url, () => { asked.push(url); return new Promise<Response>((ok) => { waiting.set(url, () => ok(fileOf(url))); }); }])));
  const drawn = () => two.page.find('.wl-sky-ground__picture').getAttribute('src')!;
  act(() => two.page.update({ ...shown, wallpaper: { ...shown.wallpaper!, id: 'summer-coast' } }));
  for (let i = 0; i < 20; i++) await tick();
  waiting.get(other)!();
  await until(() => drawn().startsWith('data:'));
  const picked = drawn();
  assert.ok(picked.startsWith('data:'), 'the picked one, with the aircraft');
  waiting.get(src)!();
  await sceneMade('dusk-city', shown);
  await tick();
  assert.ok(drawn() === picked, 'the file of the wallpaper before changes nothing');
  Object.assign(globalThis, { fetch: async (url: string) => { asked.push(url); return fileOf(url); } });
  for (const { id } of shippedWallpapers) for (const phase of [undefined, 'approach'] as const) {
    const slot = slots[id], aircraft = resolve('A320', types), drawing = await drawingText(aircraft[slot.view === 'plan' ? 'plan' : 'side'].file);
    assert.ok((await compose(id, 'A320', phase))!.url === sceneDataUrl(place({ scene: await sceneText(id), slot, aircraft, drawing, phase })), `${id} ${phase}`);
  }
  assert.deepEqual(asked.slice(1).sort(), shippedWallpapers.map((w) => w.src).sort(), 'each file once, and the one that did not come again');
});
