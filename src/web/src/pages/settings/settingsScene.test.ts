// The gallery's scene of Settings is the page itself: its data are the stage's, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/settings/settingsScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { openSettings, tick } from '../../testing/settings.ts';
import { settingsViews as told, type SettingsView } from '../../testing/settingsViews.ts';

after(close);
const { headOf } = await source('/src/stage/head.ts') as typeof import('../../stage/head.ts');
const { accountRows } = await source('/src/stage/accounts.ts') as typeof import('../../stage/accounts.ts');
const { pluginGroups } = await source('/src/stage/plugins.ts') as typeof import('../../stage/plugins.ts');
const { learn } = await source('/src/tools.ts') as typeof import('../../tools.ts');
const { places } = await source('/src/pages/registry.ts') as typeof import('../registry.ts');
const { default: Scene, views } = await source('/src/ui/gallery/scenes/settings.tsx');
const file = new URL('../../../../../design-system/line/scenes/settings.json', import.meta.url);

function dataOf({ snapshot: s, view, catalogue, device, opens, to }: SettingsView) {
  learn(catalogue);
  const open = new Set(opens.map(([key]) => key)), page = { s, view, catalogue, stale: false, lost: false, place: device ? 'device' : 'pc', open } as const;
  const { callsign, free, meta, clock } = headOf(s);
  // No address of the net stands in the design system: the scene puts what it begins with before it.
  return JSON.parse(JSON.stringify({
    title: 'Settings', places, place: page.place, header: { callsign: callsign ?? undefined, route: free, meta: meta || undefined, clock, old: false },
    accounts: accountRows(page), parts: pluginGroups(page).map(({ title, note, end, rows }) => ({ title, note, end: end && { press: end.press, text: end.text, name: end.name }, rows })), to,
  }).replaceAll('"url":"https://', '"url":"'));
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  const now = Object.fromEntries(Object.entries(told).map(([view, make]) => [view, dataOf(make())]));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  assert.deepEqual(views, Object.keys(told));
  const plain = (shell: Element) => shell.outerHTML.replace(/ (id|for|aria-(labelledby|describedby|controls))="[^"]*"/g, '').replace(/url\(#[^)]*\)/g, 'url').split(/(?=<)/);
  for (const view of views) {
    const { snapshot, view: setup, catalogue, device, opens } = told[view]();
    const { page, press, end } = await openSettings({ snapshot, holds: { view: setup, catalogue, reads: [] }, lock: { here: device ? 'device' : 'pc' } });
    for (const [key, id] of opens) if (id !== 'acct.where') await press(key, id);
    for (const [key, id] of opens) if (id === 'acct.where') { page.click(page.find(`[data-press="${id}"]`)); await tick(); assert.ok(key); }
    const drawn = plain(page.find('.wl-app-shell'));
    end();
    const place = document.body.appendChild(document.createElement('div')), root = createRoot(place);
    act(() => root.render(createElement(Scene, { view })));
    assert.deepEqual(plain(place.querySelector('.wl-app-shell')!), drawn, view);
    act(() => root.unmount());
  }
});
