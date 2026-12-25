// The gallery's scene of Flows is the page itself: its data are the stage's, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/flows/flowsScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { dialog, openFlowsPage } from '../../testing/flowsLine.ts';
import { flowsViews as told, type FlowsView } from '../../testing/flowsViews.ts';

after(close);
const { headOf } = await source('/src/stage/head.ts') as typeof import('../../stage/head.ts');
const { flowHead, flowOf } = await source('/src/stage/flows.ts') as typeof import('../../stage/flows.ts');
const { placeLine } = await source('/src/stage/placeLine.ts') as typeof import('../../stage/placeLine.ts');
const { learn } = await source('/src/tools.ts') as typeof import('../../tools.ts');
const { places } = await source('/src/pages/registry.ts') as typeof import('../registry.ts');
const { default: Scene, views } = await source('/src/ui/gallery/scenes/flows.tsx');
const file = new URL('../../../../../design-system/line/scenes/flows.json', import.meta.url);

function dataOf({ snapshot: s, view, catalogue, device, scenario, step, app, found }: FlowsView) {
  learn(catalogue);
  const { callsign, free, meta, clock } = headOf(s), place = device ? 'device' : 'pc';
  return JSON.parse(JSON.stringify({
    title: 'Flows', about: placeLine(s, 'flows'), places, place, header: { callsign: callsign ?? undefined, route: free, meta: meta || undefined, clock, old: false },
    head: flowHead(scenario), flow: flowOf({ s, view, catalogue, lost: false, place, tablet: false, scenario, open: new Set() }), step, app, found,
  }).replaceAll('"url":"https://', '"url":"'));
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  const now = Object.fromEntries(Object.entries(told).map(([view, make]) => [view, dataOf(make())]));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  assert.deepEqual(views, Object.keys(told));
  const plain = (shell: Element) => shell.outerHTML.replace(/ (id|for|aria-(labelledby|describedby|controls))="[^"]*"/g, '').replace(/url\(#[^)]*\)/g, 'url').split(/(?=<)/);
  for (const view of views) {
    const { page, end } = await openFlowsPage(told[view]()), drawn = [plain(page.find('.wl-app-shell')), ...[dialog()].flatMap((d) => (d ? [plain(d)] : []))];
    end();
    const place = document.body.appendChild(document.createElement('div')), root = createRoot(place);
    act(() => root.render(createElement(Scene, { view })));
    assert.deepEqual([plain(place.querySelector('.wl-app-shell')!), ...[dialog()].flatMap((d) => (d ? [plain(d)] : []))], drawn, view);
    act(() => root.unmount());
  }
});
