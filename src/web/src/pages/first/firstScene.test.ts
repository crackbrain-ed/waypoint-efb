// The gallery's scene of the first start is the page itself: its data are the stage's, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/first/firstScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { openView } from '../../testing/firstLine.ts';
import { firstViews as told, type FirstView } from '../../testing/firstViews.ts';

after(close);
const { headOf } = await source('/src/stage/head.ts') as typeof import('../../stage/head.ts');
const F = await source('/src/stage/first.ts') as typeof import('../../stage/first.ts');
const { learn } = await source('/src/tools.ts') as typeof import('../../tools.ts');
const { places } = await source('/src/pages/registry.ts') as typeof import('../registry.ts');
const { default: Scene, views } = await source('/src/ui/gallery/scenes/first.tsx');
const file = new URL('../../../../../design-system/line/scenes/first.json', import.meta.url);

function dataOf({ snapshot: s, view, catalogue, device, at, app }: FirstView) {
  learn(catalogue);
  const { callsign, free, meta, clock } = headOf(s), place = device ? 'device' : 'pc', open = new Set<string>();
  const apps = at === 'apps' ? F.appsOf({ s, view, catalogue, lost: false, place, tablet: false, open }) : undefined, stops = F.stopsOf(view, at, false);
  const field = at === 'name' || at === 'airline' || at === 'planner' || at === 'network' ? at : null, ways = view.scenarios, value = field ? F.savedIn(view, field) : '', proof = at === 'planner' ? F.proofOf(view) : null, book = F.bookSays();
  return JSON.parse(JSON.stringify({
    places, place, header: { callsign: callsign ?? undefined, route: free, meta: meta || undefined, clock, old: false }, line: F.lineSays(stops),
    stops: stops.map(({ id, icon, name, state, note, to }, i) => ({ id, icon, name, state, note: note ?? undefined, back: to ? F.stopSays(stops[i]) : undefined })),
    asked: F.askedOf(at, view, { apps: apps?.length ?? 0, list: 'read', looking: false, pinSet: false, here: !device }), rows: F.whereOf(at, open, !device), apps, app,
    press: at === 'apps' ? 'first.save.tools' : at === 'ways' ? 'first.save.scenarios' : at === 'pin' ? 'first.done' : 'first.next', skip: at === 'name' ? 'first.skip' : at === 'pin' ? 'first.done' : field ? `acct.skip.${field}` : undefined,
    ways: at === 'ways' ? F.waysOf().map((w) => ({ ...w, on: ways.includes(w.id) })) : undefined, notes: at === 'ways' ? F.waysSay(ways) : undefined,
    field: field ? { press: `first.save.${field}`, value, number: at === 'network' || undefined, note: proof?.text } : undefined, book: at === 'airline' ? { ...book, on: view.bookForMe === true } : undefined, pins: at === 'pin' || undefined,
  }).replaceAll('"url":"https://', '"url":"'));
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  const now = Object.fromEntries(Object.entries(told).map(([view, make]) => [view, dataOf(make())]));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  assert.deepEqual(views, Object.keys(told));
  const plain = (shell: Element) => shell.outerHTML.replace(/ (id|for|aria-(labelledby|describedby|controls))="[^"]*"/g, '').replace(/url\(#[^)]*\)/g, 'url').split(/(?=<)/);
  for (const view of views) {
    const { page, end } = await openView(told[view]), drawn = plain(page.find('.wl-app-shell'));
    end();
    const place = document.body.appendChild(document.createElement('div')), root = createRoot(place);
    act(() => root.render(createElement(Scene, { view })));
    assert.deepEqual(plain(place.querySelector('.wl-app-shell')!), drawn, view);
    act(() => root.unmount());
  }
});
