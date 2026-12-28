// The gallery's scene of Settings is the page itself: its data are the stage's, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/settings/settingsScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source, window } from '../../testing/dom.ts';
import { openSettings, tick } from '../../testing/settings.ts';
import { sectionOf, settingsViews as told, type SettingsView } from '../../testing/settingsViews.ts';

// A test that fails leaves its page open, and with it the clock of the page.
after(() => { window.close(); return close(); });
const { headOf } = await source('/src/stage/head.ts') as typeof import('../../stage/head.ts');
const { accountRows } = await source('/src/stage/accounts.ts') as typeof import('../../stage/accounts.ts');
const { overPlugins, pluginGroups } = await source('/src/stage/plugins.ts') as typeof import('../../stage/plugins.ts');
const { lookRows } = await source('/src/stage/setLook.ts') as typeof import('../../stage/setLook.ts');
const { shippedWallpapers } = await source('/src/wallpapers.ts') as typeof import('../../wallpapers.ts');
const { windowRows } = await source('/src/stage/setWindow.ts') as typeof import('../../stage/setWindow.ts');
const { notifyRows } = await source('/src/stage/setNotify.ts') as typeof import('../../stage/setNotify.ts');
const { phoneAndPin } = await source('/src/stage/setPhone.ts') as typeof import('../../stage/setPhone.ts');
const { tabletRows } = await source('/src/stage/setTablet.ts') as typeof import('../../stage/setTablet.ts');
const { backupRows } = await source('/src/stage/setBackup.ts') as typeof import('../../stage/setBackup.ts');
const { waypointRows } = await source('/src/stage/setWaypoint.ts') as typeof import('../../stage/setWaypoint.ts');
const { about } = await source('/src/pages/settings/legal.ts') as typeof import('./legal.ts');
const { VERSION, BUILD } = await source('/src/version.ts') as typeof import('../../version.ts');
const { groups } = await source('/src/pages/settings/group.ts') as typeof import('./group.ts');
const { learn } = await source('/src/tools.ts') as typeof import('../../tools.ts');
const { places } = await source('/src/pages/registry.ts') as typeof import('../registry.ts');
const { default: Scene, views } = await source('/src/ui/gallery/scenes/settings.tsx');
/** The number of the release is not the scene's: it would be drawn anew with each. */
const invented = (text: string) => text.replaceAll(`${VERSION}, build ${BUILD}`, 'x.y.z, build 1').replaceAll(`You have ${VERSION}.`, 'You have 1.1.0.');
const file = new URL('../../../../../design-system/line/scenes/settings.json', import.meta.url);

function dataOf({ snapshot: s, view, catalogue, device, opens, to, others: { phone, pin, backup, tablet, reset, notify }, area = null }: SettingsView) {
  learn(catalogue);
  const open = new Set(opens.map(([key]) => key)), page = { s, view, catalogue, stale: false, lost: false, place: device ? 'device' : 'pc', open } as const;
  const { callsign, free, meta, clock } = headOf(s);
  const where = device ? 'device' : 'pc', { rows, flight } = notifyRows(s, view, open, where, { sim: device ? null : notify, why: null, sent: null, sending: false }), none = { phone: null, pin: null };
  // No address of the net stands in the design system: the scene puts what it begins with before it.
  return JSON.parse(invented(JSON.stringify({
    title: 'Settings', at: groups.flat().find((g) => g.name === (sectionOf(to) ?? 'Look'))!.id, open: to !== undefined, places, place: page.place, header: { callsign: callsign ?? undefined, route: free, meta: meta || undefined, clock, old: false },
    accounts: accountRows(page), over: overPlugins(pluginGroups(page)), parts: pluginGroups(page).map(({ title, note, end, rows }) => ({ title, note, end: end && { press: end.press, text: end.text, name: end.name }, rows })), to: to ?? null,
    look: lookRows({ s, view, catalogue, where, theme: 'dark', choice: null, shipped: shippedWallpapers.map(({ id, name }) => ({ id, name, src: '{picture}' })), thumbs: {}, sky: null, ends: null, draft: {}, busy: null, reading: false }),
    window: windowRows(s, view, where), notify: { rows, flight }, phone: [...phoneAndPin({ phone, pin, why: none, where, area, wrong: null, wait: 0, copies: true, copied: null, tips: view.wallpaper.showTips }), ...(device ? [] : tabletRows(tablet, null))],
    logbook: backupRows({ view: backup, why: null, where, back: null }), waypoint: waypointRows({ s, view, where, reset: device ? null : reset, why: null, early: null }, about),
  }).replaceAll('"url":"https://', '"url":"').replaceAll('http://192.168.0.20:48800', '{phone}')));
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  // What a view has as the first one has it is written once.
  const [[first, whole], ...rest] = Object.entries(told).map(([view, make]) => [view, dataOf(make())] as const);
  const now = Object.fromEntries([[first, whole], ...rest.map(([view, data]) => [view, Object.fromEntries(Object.entries(data).filter(([key, one]) => JSON.stringify(one) !== JSON.stringify(whole[key])))])]);
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  assert.deepEqual(views, Object.keys(told));
  const plain = (shell: Element) => invented(shell.outerHTML).replace(/(<div class="wl-sky-ground")[^>]*>/g, '$1>').replace(/ (id|for|aria-(labelledby|describedby|controls))="[^"]*"/g, '').replace(/url\(#[^)]*\)/g, 'url').replace(/(<img class="wl-picture-choice__image"[^>]* src=)"[^"]*"/g, '$1""').split(/(?=<)/);
  for (const view of views) {
    const { snapshot, view: setup, catalogue, device, opens, to, others } = told[view](), at = sectionOf(to);
    const { page, press, section, end } = await openSettings({ snapshot, holds: { view: setup, catalogue, reads: [], others }, lock: { here: device ? 'device' : 'pc', pinSet: others.pin.pinSet } });
    if (at) section(at);
    for (const [key, id, text] of opens) if (id !== 'acct.where') await press(key, id, text);
    for (const [key, id] of opens) if (id === 'acct.where') { page.click(page.find(`[data-press="${id}"]`)); await tick(); assert.ok(key); }
    // The lines about wayPoint itself have scenes of their own (standing), and the way to a file is never seen.
    const shell = page.find('.wl-app-shell').cloneNode(true) as Element;
    shell.querySelectorAll('.wl-banner, input[type="file"]').forEach((b) => b.remove());
    const drawn = plain(shell);
    end();
    const place = document.body.appendChild(document.createElement('div')), root = createRoot(place);
    act(() => root.render(createElement(Scene, { view })));
    assert.deepEqual(plain(place.querySelector('.wl-app-shell')!), drawn, view);
    act(() => root.unmount());
  }
});
