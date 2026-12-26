// The code of a page comes by itself. Until it is there the splash and the start picture stay; where it does not come the pilot reads that, and
// one press loads the page anew. An old page never stands in its place.
import assert from 'node:assert/strict';
import { after, afterEach, beforeEach, test } from 'node:test';
import type { Snapshot } from './state.ts';
import { act, close, createElement, createRoot, document, source, window } from './testing/dom.ts';
import { tick } from './testing/line.ts';
import { load } from './testing/snapshots.ts';

Object.assign(globalThis, { location: window.location });
const { App } = await source('/src/App.tsx') as typeof import('./App.tsx');
const { entryFor } = await source('/src/pages/registry.ts') as typeof import('./pages/registry.ts');
const { again } = await source('/src/pages/around/NoPage.tsx') as typeof import('./pages/around/NoPage.tsx');
const { LONGEST } = await source('/src/startPicture.ts') as typeof import('./startPicture.ts');
after(close);

/** Also where a test fails: a page that stays mounted keeps the run from ending. */
let end = () => {};
afterEach(() => end());
const entry = entryFor('start')!, real = entry.load;
/** The whole page, as main.tsx draws it, with a core of the test's and with the code of its first page in the test's hand. */
async function begun(told: Snapshot | null, locked = false) {
  let come!: () => void, fail!: () => void, drawn = 0;
  entry.load = () => new Promise((ok, no) => { come = () => ok({ default: (() => createElement('p', { id: 'the-page' })) as never }); fail = () => no(new Error('404')); });
  const sockets: { onmessage?: (e: { data: string }) => void; close(): void }[] = [];
  Object.assign(globalThis, {
    WebSocket: class { constructor() { sockets.push(this as never); } close() {} },
    fetch: (url: string) => (url === '/api/lock' ? Promise.resolve(Response.json({ locked, pinSet: locked, waitSeconds: 0, asksWaiting: 0, here: locked ? 'device' : 'pc' })) : new Promise(() => {})),
  });
  const place = document.body.appendChild(document.createElement('div')), root = createRoot(place), onDrawn = () => { drawn++; };
  await act(async () => root.render(createElement(App, { onDrawn, line: { still: true } })));
  await tick();
  if (told) await act(async () => sockets[0].onmessage!({ data: JSON.stringify(told) }));
  await tick();
  end = () => { act(() => root.unmount()); place.remove(); entry.load = real; end = () => {}; };
  return { place, drawn: () => drawn, come: async () => { await act(async () => come()); await tick(); }, fail: async () => { await act(async () => fail()); await tick(); } };
}
beforeEach(() => { again.load = () => { throw new Error('nobody pressed'); }; });

test('a locked page is drawn: it waits for no other code', async () => {
  const b = await begun(null, true);
  assert.equal(b.drawn(), 1);
});

test('a page whose code does not come says so, with one press that loads anew, and never the old page', async () => {
  const b = await begun(load('start-signed-out'));
  assert.ok(b.place.querySelector('.wl-nav-rail'), 'the frame stands');
  assert.equal(b.drawn(), 0, 'and the splash with it');
  await b.fail();
  assert.equal(b.place.querySelector('.wl-sentence__words')!.textContent, "This page can't be loaded.");
  assert.equal(b.drawn(), 1, 'the pilot sees it: the splash goes');
  assert.equal(b.place.querySelectorAll('.wp-app, .wl-page-around__today').length, 0, 'no old page');
  assert.ok(b.place.querySelector('.wl-nav-rail button:not([disabled])'), 'the other places can be opened');
  const press = b.place.querySelectorAll<HTMLElement>('main button');
  assert.deepEqual([...press].map((x) => x.textContent), ['Try again']);
  let loads = 0;
  again.load = () => { loads++; };
  act(() => press[0].click());
  assert.equal(loads, 1);
});

test('a page whose code never comes says so when the start picture is over, and is drawn should it still come', async () => {
  const b = await begun(load('start-signed-out'));
  await act(async () => { await new Promise((ok) => setTimeout(ok, LONGEST - 1500)); });
  assert.equal(b.place.querySelector('.wl-sentence__words'), null);
  await act(async () => { await new Promise((ok) => setTimeout(ok, 2500)); });
  assert.equal(b.place.querySelector('.wl-sentence__words')!.textContent, 'This page is not loaded yet.');
  assert.equal(b.place.querySelectorAll('main button').length, 1);
  assert.equal(b.drawn(), 1);
  await b.come();
  assert.ok(b.place.querySelector('#the-page'), 'it is drawn after all');
  assert.equal(b.place.querySelector('.wl-sentence__words'), null);
});

test('the splash waits for the page itself: a frame whose page is still on its way is not drawn yet', async () => {
  const b = await begun(load('start-signed-out'));
  assert.ok(b.place.querySelector('.wl-nav-rail'), 'the frame stands');
  assert.equal(b.place.querySelector('#the-page'), null);
  assert.equal(b.drawn(), 0, 'and the splash with it');
  await b.come();
  assert.ok(b.place.querySelector('#the-page'));
  assert.equal(b.drawn(), 1);
});
