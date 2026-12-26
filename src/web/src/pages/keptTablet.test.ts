// R6, the rule of the tablet's version: every route that opens a window on the PC waits for the page's question, and nothing goes out behind it.
// The other rules that are kept are in kept.test.ts.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, afterEach, test } from 'node:test';
import { WINDOW_ROUTES } from '../onThePc.ts';

process.env.WAYPOINT_PAGE = 'tablet';
const line = await import('../testing/line.ts'), { load } = await import('../testing/snapshots.ts'), { act, close, document, source } = await import('../testing/dom.ts');
// The page's own module: what is imported by its path is another copy.
const { post } = await source('/src/answer.ts') as typeof import('../answer.ts');
const { tick } = line, ends: (() => void)[] = [];
after(close);
afterEach(() => { ends.splice(0).forEach((end) => end()); });

const SAYS = "This opens on your PC's screen. It can cover the sim.";
const question = () => [...document.querySelectorAll<HTMLElement>('.wl-dialog')].find((d) => d.querySelector('[data-press="pc.open"]')) ?? null;
const answer = async (id: 'pc.open' | 'pc.notNow') => { act(() => question()!.querySelector<HTMLElement>(`[data-press="${id}"]`)!.click()); await tick(); };
const open = async (more: object = {}) => { const all = await line.openLine(load('start-empty'), { lock: { here: 'device', ...more } }); ends.push(all.end); return all; };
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
